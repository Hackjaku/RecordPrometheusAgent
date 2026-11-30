using System.Net;
using System.Collections.Concurrent;

using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;

using PrometheusAgent.Metrics;
using PrometheusAgent.Configuration;

namespace PrometheusAgent.Services;

public sealed partial class QnapMonitor {
    private const string PoolBaseOid =
        "1.3.6.1.4.1.24681.1.4.1.1.1.2.2";

    private const string VolumeBaseOid =
        "1.3.6.1.4.1.24681.1.4.1.1.1.2.3";

    private readonly ConcurrentDictionary<
    (string Name, string Host, string Type),
    HashSet<string>> _knownStorage = new();

    private readonly ConcurrentDictionary<
        (string Name, string Host, string Volume),
        (string Name, string Status)> _knownVolumeInfo = new();

    private static Dictionary<int, QnapStorageInfo> ParseStorageTable(
    IEnumerable<Variable> variables,
    string baseOid) {
        var resources = new Dictionary<int, QnapStorageInfo>();
        var prefix = baseOid + ".2.1.";

        foreach (var variable in variables) {
            var oid = variable.Id.ToString();

            if (!oid.StartsWith(prefix, StringComparison.Ordinal))
                continue;

            var parts = oid[prefix.Length..].Split('.');

            if (parts.Length != 2 ||
                !int.TryParse(parts[0], out var column) ||
                !int.TryParse(parts[1], out var index))
                continue;

            if (!resources.TryGetValue(index, out var resource)) {
                resource = new QnapStorageInfo {
                    Index = index
                };

                resources.Add(index, resource);
            }

            switch (column) {
                case 2 when variable.Data is Integer32 id:
                    resource.Id = id.ToInt32();
                    break;

                case 3 when variable.Data is Counter64 capacity:
                    resource.CapacityBytes = capacity.ToUInt64();
                    break;

                case 4 when variable.Data is Counter64 free:
                    resource.FreeBytes = free.ToUInt64();
                    break;

                case 5 when variable.Data is Integer32 nativeStatus:
                    resource.NativeStatus = nativeStatus.ToInt32();
                    break;

                case 5 when variable.Data is OctetString textStatus:
                    resource.TextStatus = textStatus.ToString();
                    break;

                case 6 when variable.Data is Integer32 ssdCache:
                    resource.SsdCache = ssdCache.ToInt32();
                    break;

                case 7 when variable.Data is Integer32 thin:
                    resource.Thin = thin.ToInt32();
                    break;

                case 8 when variable.Data is OctetString name:
                    resource.Name = name.ToString();
                    break;
            }
        }

        return resources;
    }

    private static int ParseVolumeStatus(string? status) {
        return status?.Trim().ToUpperInvariant() switch {
            "READY" => 0,
            "GOOD" => 0,
            "NORMAL" => 0,
            "HEALTHY" => 0,

            "WARNING" => 1,
            "DEGRADED" => 1,

            "NOT READY" => 2,
            "UNAVAILABLE" => 2,
            "UNMOUNTED" => 2,
            "OFFLINE" => 2,

            "ERROR" => 3,
            "FAILED" => 3,

            _ => -1
        };
    }

    private void PublishStorageMetrics(
    QnapDeviceConfig device,
    QnapStorageInfo resource,
    MetricDefinitions.QnapStorageMetrics metrics,
    bool isVolume) {
        var id = resource.Id!.Value.ToString();

        var labels = new[]
        {
        device.Name,
        device.Host,
        id
    };

        double status = isVolume
            ? ParseVolumeStatus(resource.TextStatus)
            : resource.NativeStatus.HasValue
                ? resource.NativeStatus.Value
                : double.NaN;

        metrics.Status.WithLabels(labels).Set(status);

        metrics.Capacity.WithLabels(labels).Set(
            resource.CapacityBytes.HasValue
                ? (double)resource.CapacityBytes.Value
                : double.NaN);

        metrics.Free.WithLabels(labels).Set(
            resource.FreeBytes.HasValue
                ? (double)resource.FreeBytes.Value
                : double.NaN);

        if (!isVolume)
            return;

        MetricDefinitions.QnapVolumeThin
            .WithLabels(labels)
            .Set(NormalizeStorageFlag(resource.Thin));

        MetricDefinitions.QnapVolumeSsdCache
            .WithLabels(labels)
            .Set(NormalizeStorageFlag(resource.SsdCache));

        var name = resource.Name?.Trim() ?? "Unknown";
        var textStatus = resource.TextStatus?.Trim() ?? "Unknown";

        var key = (device.Name, device.Host, id);

        if (_knownVolumeInfo.TryGetValue(key, out var previous)) {
            if (previous.Name != name ||
                previous.Status != textStatus) {
                MetricDefinitions.QnapVolumeInfo.RemoveLabelled(
                    device.Name,
                    device.Host,
                    id,
                    previous.Name,
                    previous.Status);
            }
        }

        MetricDefinitions.QnapVolumeInfo
            .WithLabels(
                device.Name,
                device.Host,
                id,
                name,
                textStatus)
            .Set(1);

        _knownVolumeInfo[key] = (name, textStatus);
    }

    private static double NormalizeStorageFlag(int? value) {
        return value switch {
            0 => 0,
            1 => 1,
            _ => double.NaN
        };
    }

    private void RemoveStorageMetrics(
    QnapDeviceConfig device,
    string id,
    MetricDefinitions.QnapStorageMetrics metrics,
    bool isVolume) {
        var labels = new[]
        {
        device.Name,
        device.Host,
        id
    };

        metrics.Status.RemoveLabelled(labels);
        metrics.Capacity.RemoveLabelled(labels);
        metrics.Free.RemoveLabelled(labels);

        if (!isVolume)
            return;

        MetricDefinitions.QnapVolumeThin.RemoveLabelled(labels);
        MetricDefinitions.QnapVolumeSsdCache.RemoveLabelled(labels);

        var key = (device.Name, device.Host, id);

        if (_knownVolumeInfo.TryRemove(key, out var previous)) {
            MetricDefinitions.QnapVolumeInfo.RemoveLabelled(
                device.Name,
                device.Host,
                id,
                previous.Name,
                previous.Status);
        }
    }

    private void CollectStorage(
    QnapDeviceConfig device,
    string baseOid,
    string resourceType,
    int? expectedCount,
    MetricDefinitions.QnapStorageMetrics metrics) {
        var isVolume = resourceType == "volume";

        var key = (device.Name, device.Host, resourceType);

        var knownResources = _knownStorage.GetOrAdd(
            key, _ => new HashSet<string>());

        // Track both old and newly discovered IDs for failure cleanup.
        var cleanupIds = new HashSet<string>(knownResources);

        var deviceLabels = new[]
        {
        device.Name,
        device.Host
    };

        metrics.ExpectedCount
            .WithLabels(deviceLabels)
            .Set(expectedCount.HasValue
                ? expectedCount.Value
                : double.NaN);

        try {
            var endpoint = new IPEndPoint(
                IPAddress.Parse(device.Host),
                device.Port);

            var results = new List<Variable>();

            Messenger.Walk(
                VersionCode.V2,
                endpoint,
                new OctetString(device.Community),
                new ObjectIdentifier(baseOid),
                results,
                _config.TimeoutMs,
                WalkMode.WithinSubtree);

            var countOid = baseOid + ".1.0";

            var countVariable = results.FirstOrDefault(
                v => v.Id.ToString() == countOid);

            if (countVariable?.Data is not Integer32 countData) {
                throw new InvalidOperationException(
                    $"{resourceType} count not returned.");
            }

            var count = countData.ToInt32();

            if (count < 0) {
                throw new InvalidOperationException(
                    $"Invalid {resourceType} count: {count}");
            }

            var resources = ParseStorageTable(results, baseOid);

            if (resources.Count != count) {
                throw new InvalidOperationException(
                    $"{resourceType} count mismatch: " +
                    $"reported {count}, discovered {resources.Count}.");
            }

            if (resources.Values.Any(r => !r.Id.HasValue)) {
                throw new InvalidOperationException(
                    $"Missing {resourceType} identifier.");
            }

            var currentResources = resources.Values
                .Select(r => r.Id!.Value.ToString())
                .ToHashSet();

            if (currentResources.Count != resources.Count) {
                throw new InvalidOperationException(
                    $"Duplicate {resourceType} identifiers.");
            }

            cleanupIds.UnionWith(currentResources);

            // Remove resources that no longer exist.
            foreach (var id in knownResources.Except(currentResources)) {
                RemoveStorageMetrics(
                    device, id, metrics, isVolume);
            }

            // Publish discovered resources.
            foreach (var resource in resources.Values) {
                PublishStorageMetrics(
                    device, resource, metrics, isVolume);
            }

            _knownStorage[key] = currentResources;

            metrics.Count.WithLabels(deviceLabels).Set(count);
            metrics.Up.WithLabels(deviceLabels).Set(1);
        }
        catch (Exception ex) {
            metrics.Up.WithLabels(deviceLabels).Set(0);
            metrics.Count.WithLabels(deviceLabels).Set(double.NaN);

            foreach (var id in cleanupIds) {
                RemoveStorageMetrics(
                    device, id, metrics, isVolume);
            }

            _knownStorage[key] = new HashSet<string>();

            Console.WriteLine(
                $"[QNAP] {device.Name}: " +
                $"{resourceType} collection failed: {ex.Message}");
        }
    }

    private void CollectStoragePools(QnapDeviceConfig device) {
        CollectStorage(
            device,
            PoolBaseOid,
            "pool",
            device.ExpectedPoolCount,
            MetricDefinitions.QnapPool);
    }

    private void CollectVolumes(QnapDeviceConfig device) {
        CollectStorage(
            device,
            VolumeBaseOid,
            "volume",
            device.ExpectedVolumeCount,
            MetricDefinitions.QnapVolume);
    }

}
