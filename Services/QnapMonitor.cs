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

    public QnapMonitor(QnapConfig config) {
        _config = config;
    }

    public void Start(CancellationToken cancellationToken) {
        _ = Task.Run(
            () => RunAsync(cancellationToken),
            cancellationToken
        );
    }

    private async Task RunAsync(CancellationToken cancellationToken) {
        while (!cancellationToken.IsCancellationRequested) {

            await Task.WhenAll(
                _config.Devices.Select(device =>
                    Task.Run(
                        () => UpdateMetrics(device),
                        cancellationToken
                    )
                )
            );

            await Task.Delay(
                TimeSpan.FromSeconds(_config.IntervalSeconds),
                cancellationToken
            );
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

    private sealed class QnapDiskInfo {
        public int Index { get; set; }
        public string Name { get; set; } = "";
        public string Model { get; set; } = "";
        public int? Status { get; set; }
        public int? Temperature { get; set; }
        public ulong? CapacityBytes { get; set; }
        public string? SmartStatus { get; set; }
    }
}
