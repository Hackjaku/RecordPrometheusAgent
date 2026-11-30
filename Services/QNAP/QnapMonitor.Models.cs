namespace PrometheusAgent.Services;

public sealed partial class QnapMonitor {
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
