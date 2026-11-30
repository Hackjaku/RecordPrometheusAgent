using System.Net;
using System.Collections.Concurrent;

using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;

using PrometheusAgent.Metrics;
using PrometheusAgent.Configuration;

namespace PrometheusAgent.Services;

public sealed class QnapMonitor : IMonitor {

    private readonly ConcurrentDictionary<
        (string Name, string Host),
        int[]
    > _knownDisks = new();
    private readonly QnapConfig _config;

    private const string DiskTableOid =
        "1.3.6.1.4.1.24681.1.3.11.1";

    private const string AlternativeTemperatureOid =
        "1.3.6.1.4.1.24681.1.4.1.1.1.1.5.2.1.6";

    private const string RaidBaseOid =
        "1.3.6.1.4.1.24681.1.4.1.1.1.2.1";

    private const string RaidCountOid = RaidBaseOid + ".1.0";

    private const string RaidTableOid = RaidBaseOid + ".2.1";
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

    private readonly ConcurrentDictionary<
    (string Name, string Host),
    HashSet<string>> _knownRaids = new();

    private readonly ConcurrentDictionary<
        (string Name, string Host, string Raid),
        (string Level, string Status)> _knownRaidInfo = new();

    public QnapMonitor(QnapConfig config) {
        _config = config;
    }

    public void Start(CancellationToken cancellationToken) {
        _ = Task.Run(
            () => RunAsync(cancellationToken),
            cancellationToken
        );
    }

    private async Task RunAsync(
        CancellationToken cancellationToken) {
        while (!cancellationToken.IsCancellationRequested) {
            await Task.WhenAll(
                _config.Devices.Select(device =>
                    Task.Run(() => {
                        UpdateMetrics(device);
                        CollectRaidGroups(device);
                        CollectStoragePools(device);
                        CollectVolumes(device);
                    }, cancellationToken)));

            await Task.Delay(
                TimeSpan.FromSeconds(_config.IntervalSeconds),
                cancellationToken);
        }
    }

    private void UpdateMetrics(QnapDeviceConfig device) {
        try {
            var endpoint = new IPEndPoint(
                IPAddress.Parse(device.Host),
                device.Port
            );

            var results = new List<Variable>();

            Messenger.Walk(
                VersionCode.V2,
                endpoint,
                new OctetString(device.Community),
                new ObjectIdentifier(DiskTableOid),
                results,
                _config.TimeoutMs,
                WalkMode.WithinSubtree
            );

            if (results.Count == 0) {
                throw new InvalidOperationException(
                    "No disk status entries returned."
                );
            }

            var disks = ParseDiskTable(results);

            if (disks.Count == 0 ||
                !disks.Values.Any(d => d.Status.HasValue)) {
                throw new InvalidOperationException(
                    "No valid disk status entries returned."
                );
            }

            var key = (device.Name, device.Host);

            var knownDisks = _knownDisks.GetOrAdd(
                key,
                Array.Empty<int>()
            );

            var allDisks = disks.Keys
                .Union(knownDisks)
                .Union(device.ExpectedDisks)
                .Distinct()
                .ToArray();

            _knownDisks[key] = allDisks;

            FillMissingTemperatures(device, endpoint, disks);

            foreach (var index in allDisks) {
                if (disks.TryGetValue(index, out var disk)) {
                    PublishDiskMetrics(device, disk);
                }
                else {
                    PublishDiskMetrics(device, new QnapDiskInfo {
                        Index = index
                    });
                }
            }

            MetricDefinitions.QnapUp
                .WithLabels(device.Name, device.Host)
                .Set(1);
        }
        catch (Exception ex) {
            MetricDefinitions.QnapUp
                .WithLabels(device.Name, device.Host)
                .Set(0);

            InvalidateDiskMetrics(device);

            Console.WriteLine(
                $"[QNAP] {device.Name}: {ex.Message}"
            );
        }
    }

    private static Dictionary<int, QnapDiskInfo> ParseDiskTable(IEnumerable<Variable> variables) {
        var disks = new Dictionary<int, QnapDiskInfo>();
        var prefix = DiskTableOid + ".";

        foreach (var variable in variables) {
            var oid = variable.Id.ToString();

            if (!oid.StartsWith(prefix, StringComparison.Ordinal))
                continue;

            var parts = oid[prefix.Length..].Split('.');

            if (parts.Length != 2 ||
                !int.TryParse(parts[0], out var column) ||
                !int.TryParse(parts[1], out var index))
                continue;

            if (!disks.TryGetValue(index, out var disk)) {
                disk = new QnapDiskInfo { Index = index };
                disks.Add(index, disk);
            }

            switch (column) {
                case 2 when variable.Data is OctetString name:
                    disk.Name = name.ToString();
                    break;

                case 3 when variable.Data is Integer32 temperature:
                    disk.Temperature = temperature.ToInt32();
                    break;

                case 4 when variable.Data is Integer32 status:
                    disk.Status = status.ToInt32();
                    break;

                case 5 when variable.Data is OctetString model:
                    disk.Model = model.ToString();
                    break;

                case 6 when variable.Data is Counter64 capacity:
                    disk.CapacityBytes = capacity.ToUInt64();
                    break;

                case 7 when variable.Data is OctetString smart:
                    disk.SmartStatus = smart.ToString();
                    break;
            }
        }

        return disks;
    }

    private static void PublishDiskMetrics(
    QnapDeviceConfig device,
    QnapDiskInfo disk
) {
        var labels = new[] {
        device.Name,
        device.Host,
        disk.Index.ToString()
    };

        var present = DetectDiskPresence(disk);

        var expected = device.ExpectedDisks.Count > 0
            ? (device.ExpectedDisks.Contains(disk.Index) ? 1.0 : 0.0)
            : double.NaN;

        MetricDefinitions.QnapDiskStatus
            .WithLabels(labels)
            .Set(disk.Status.HasValue
                ? disk.Status.Value
                : double.NaN);

        MetricDefinitions.QnapDiskPresent
            .WithLabels(labels)
            .Set(present);

        MetricDefinitions.QnapDiskExpected
            .WithLabels(labels)
            .Set(expected);

        MetricDefinitions.QnapDiskTemperature
            .WithLabels(labels)
            .Set(disk.Temperature is > 0 && present == 1
                ? disk.Temperature.Value
                : double.NaN);

        MetricDefinitions.QnapDiskCapacity
            .WithLabels(labels)
            .Set(disk.CapacityBytes.HasValue
                ? (double)disk.CapacityBytes.Value
                : double.NaN);

        MetricDefinitions.QnapDiskSmartStatus
            .WithLabels(labels)
            .Set(ParseSmartStatus(disk.SmartStatus));
    }

    private void InvalidateDiskMetrics(QnapDeviceConfig device) {
        var key = (device.Name, device.Host);

        var knownDisks = _knownDisks.GetOrAdd(
            key,
            Array.Empty<int>()
        );

        var allDisks = knownDisks
            .Union(device.ExpectedDisks)
            .Distinct();

        foreach (var index in allDisks) {
            PublishDiskMetrics(device, new QnapDiskInfo {
                Index = index
            });
        }
    }

    private void FillMissingTemperatures(
        QnapDeviceConfig device,
        IPEndPoint endpoint,
        Dictionary<int, QnapDiskInfo> disks
    ) {
        var candidates = disks.Values
            .Where(d =>
                DetectDiskPresence(d) == 1 &&
                d.Temperature is null or <= 0)
            .ToArray();

        if (candidates.Length == 0)
            return;

        var results = new List<Variable>();

        try {
            Messenger.Walk(
                VersionCode.V2,
                endpoint,
                new OctetString(device.Community),
                new ObjectIdentifier(AlternativeTemperatureOid),
                results,
                _config.TimeoutMs,
                WalkMode.WithinSubtree
            );

            foreach (var variable in results) {
                var suffix = variable.Id.ToString().Split('.').Last();

                if (!int.TryParse(suffix, out var index))
                    continue;

                if (variable.Data is not Integer32 temperature)
                    continue;

                var value = temperature.ToInt32();

                if (value <= 0)
                    continue;

                var disk = candidates.FirstOrDefault(d => d.Index == index);

                if (disk is not null) {
                    disk.Temperature = value;
                }
            }
        }
        catch (Exception ex) {
            Console.WriteLine(
                $"[QNAP] {device.Name}: Temperature fallback failed: " +
                ex.Message
            );
        }
    }

    private static int ParseSmartStatus(string? status) {
        return status?.Trim().ToUpperInvariant() switch {
            "GOOD" => 0,
            "WARNING" => 1,
            "ERROR" => 2,
            "FAILED" => 2,
            "BAD" => 2,
            _ => -1
        };
    }

    private static double DetectDiskPresence(QnapDiskInfo disk) {
        var hasCapacity = disk.CapacityBytes is > 0;

        var hasModel =
            !string.IsNullOrWhiteSpace(disk.Model) &&
            disk.Model.Trim() != "--";

        if (disk.Status == -5) {
            return hasCapacity || hasModel
                ? double.NaN
                : 0;
        }

        if (hasCapacity || hasModel)
            return 1;

        if (disk.Status is 0 or -9)
            return 1;

        return double.NaN;
    }

    private static Dictionary<int, QnapRaidInfo> ParseRaidTable(
    IEnumerable<Variable> variables) {
        var raids = new Dictionary<int, QnapRaidInfo>();
        var prefix = RaidTableOid + ".";

        foreach (var variable in variables) {
            var oid = variable.Id.ToString();

            if (!oid.StartsWith(prefix, StringComparison.Ordinal))
                continue;

            var parts = oid[prefix.Length..].Split('.');

            if (parts.Length != 2 ||
                !int.TryParse(parts[0], out var column) ||
                !int.TryParse(parts[1], out var index))
                continue;

            if (!raids.TryGetValue(index, out var raid)) {
                raid = new QnapRaidInfo {
                    Index = index
                };

                raids.Add(index, raid);
            }

            switch (column) {
                case 2 when variable.Data is Integer32 id:
                    raid.Id = id.ToInt32();
                    break;

                case 3 when variable.Data is Counter64 capacity:
                    raid.CapacityBytes = capacity.ToUInt64();
                    break;

                case 4 when variable.Data is Counter64 free:
                    raid.FreeBytes = free.ToUInt64();
                    break;

                case 5 when variable.Data is OctetString status:
                    raid.Status = status.ToString();
                    break;

                case 6 when variable.Data is Integer32 bitmap:
                    raid.Bitmap = bitmap.ToInt32();
                    break;

                case 7 when variable.Data is OctetString level:
                    raid.Level = level.ToString();
                    break;
            }
        }

        return raids;
    }

    private static int ParseRaidStatus(string? status) {
        return status?.Trim().ToUpperInvariant() switch {
            "READY" => 0,
            "GOOD" => 0,
            "NORMAL" => 0,
            "HEALTHY" => 0,

            "DEGRADED" => 1,

            "REBUILDING" => 2,
            "RESYNCING" => 2,

            "FAILED" => 3,
            "ERROR" => 3,
            "INACTIVE" => 3,

            _ => -1
        };
    }

    private void PublishRaidMetrics(
    QnapDeviceConfig device,
    QnapRaidInfo raid) {
        var raidId = (raid.Id ?? raid.Index).ToString();

        var labels = new[]
        {
        device.Name,
        device.Host,
        raidId
    };

        var level = raid.Level?.Trim() ?? "Unknown";
        var status = raid.Status?.Trim() ?? "Unknown";

        MetricDefinitions.QnapRaidStatus
            .WithLabels(labels)
            .Set(ParseRaidStatus(raid.Status));

        MetricDefinitions.QnapRaidCapacity
            .WithLabels(labels)
            .Set(raid.CapacityBytes.HasValue
                ? (double)raid.CapacityBytes.Value
                : double.NaN);

        MetricDefinitions.QnapRaidFree
            .WithLabels(labels)
            .Set(raid.FreeBytes.HasValue
                ? (double)raid.FreeBytes.Value
                : double.NaN);

        var key = (device.Name, device.Host, raidId);

        if (_knownRaidInfo.TryGetValue(key, out var previous)) {
            if (previous.Level != level ||
                previous.Status != status) {
                MetricDefinitions.QnapRaidInfo.RemoveLabelled(
                    device.Name,
                    device.Host,
                    raidId,
                    previous.Level,
                    previous.Status);
            }
        }

        MetricDefinitions.QnapRaidInfo
            .WithLabels(
                device.Name,
                device.Host,
                raidId,
                level,
                status)
            .Set(1);

        _knownRaidInfo[key] = (level, status);
    }

    private void RemoveRaidMetrics(
    QnapDeviceConfig device,
    string raidId) {
        var labels = new[]
        {
        device.Name,
        device.Host,
        raidId
    };

        MetricDefinitions.QnapRaidStatus.RemoveLabelled(labels);
        MetricDefinitions.QnapRaidCapacity.RemoveLabelled(labels);
        MetricDefinitions.QnapRaidFree.RemoveLabelled(labels);

        var key = (device.Name, device.Host, raidId);

        if (_knownRaidInfo.TryRemove(key, out var previous)) {
            MetricDefinitions.QnapRaidInfo.RemoveLabelled(
                device.Name,
                device.Host,
                raidId,
                previous.Level,
                previous.Status);
        }
    }

    private void CollectRaidGroups(QnapDeviceConfig device) {
        var key = (device.Name, device.Host);

        var knownRaids = _knownRaids.GetOrAdd(
            key, _ => new HashSet<string>());

        MetricDefinitions.QnapRaidExpectedCount
            .WithLabels(device.Name, device.Host)
            .Set(device.ExpectedRaidCount.HasValue
                ? device.ExpectedRaidCount.Value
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
                new ObjectIdentifier(RaidBaseOid),
                results,
                _config.TimeoutMs,
                WalkMode.WithinSubtree);

            var countVariable = results.FirstOrDefault(
                v => v.Id.ToString() == RaidCountOid);

            if (countVariable?.Data is not Integer32 countData) {
                throw new InvalidOperationException(
                    "RAID count not returned by NAS.");
            }

            var count = countData.ToInt32();

            if (count < 0) {
                throw new InvalidOperationException(
                    $"Invalid RAID count: {count}");
            }

            var raids = ParseRaidTable(results);

            if (raids.Count != count) {
                throw new InvalidOperationException(
                    $"RAID count mismatch: reported {count}, " +
                    $"discovered {raids.Count}.");
            }

            var currentRaids = raids.Values
                .Select(r => (r.Id ?? r.Index).ToString())
                .ToHashSet();

            if (currentRaids.Count != raids.Count) {
                throw new InvalidOperationException(
                    "Duplicate RAID identifiers returned.");
            }

            // Remove RAID groups that no longer exist.
            foreach (var raidId in knownRaids.Except(currentRaids)) {
                RemoveRaidMetrics(device, raidId);
            }

            // Publish current RAID groups.
            foreach (var raid in raids.Values) {
                PublishRaidMetrics(device, raid);
            }

            _knownRaids[key] = currentRaids;

            MetricDefinitions.QnapRaidCount
                .WithLabels(device.Name, device.Host)
                .Set(count);

            MetricDefinitions.QnapRaidUp
                .WithLabels(device.Name, device.Host)
                .Set(1);
        }
        catch (Exception ex) {
            MetricDefinitions.QnapRaidUp
                .WithLabels(device.Name, device.Host)
                .Set(0);

            MetricDefinitions.QnapRaidCount
                .WithLabels(device.Name, device.Host)
                .Set(double.NaN);

            foreach (var raidId in knownRaids) {
                RemoveRaidMetrics(device, raidId);
            }

            _knownRaids[key] = new HashSet<string>();

            Console.WriteLine(
                $"[QNAP] {device.Name}: " +
                $"RAID collection failed: {ex.Message}");
        }
    }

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

    private sealed class QnapDiskInfo {
        public int Index { get; set; }
        public string Name { get; set; } = "";
        public string Model { get; set; } = "";
        public int? Status { get; set; }
        public int? Temperature { get; set; }
        public ulong? CapacityBytes { get; set; }
        public string? SmartStatus { get; set; }
    }

    private sealed class QnapRaidInfo {
        public int Index { get; set; }
        public int? Id { get; set; }

        public ulong? CapacityBytes { get; set; }
        public ulong? FreeBytes { get; set; }

        public string? Status { get; set; }
        public string? Level { get; set; }

        public int? Bitmap { get; set; }
    }

    private sealed class QnapStorageInfo {
        public int Index { get; set; }
        public int? Id { get; set; }

        public ulong? CapacityBytes { get; set; }
        public ulong? FreeBytes { get; set; }

        public int? NativeStatus { get; set; }
        public string? TextStatus { get; set; }

        // Volume-specific properties
        public string? Name { get; set; }
        public int? SsdCache { get; set; }
        public int? Thin { get; set; }
    }
}
