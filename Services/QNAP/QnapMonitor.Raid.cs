using System.Net;
using System.Collections.Concurrent;

using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;

using PrometheusAgent.Metrics;
using PrometheusAgent.Configuration;

namespace PrometheusAgent.Services;

public sealed partial class QnapMonitor {
    private const string RaidBaseOid = "1.3.6.1.4.1.24681.1.4.1.1.1.2.1";

    private const string RaidCountOid = RaidBaseOid + ".1.0";

    private const string RaidTableOid = RaidBaseOid + ".2.1";

    private readonly ConcurrentDictionary<(string Name, string Host), HashSet<string>> _knownRaids = new();

    private readonly ConcurrentDictionary<(string Name, string Host, string Raid), (string Level, string Status)> _knownRaidInfo = new();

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

}
