using Microsoft.Extensions.Configuration;

namespace PrometheusAgent.Configuration;

public sealed class AgentConfig {
    public PrometheusConfig Prometheus { get; set; } = new();
    public MonitoringConfig Monitoring { get; set; } = new();
}

public sealed class PrometheusConfig {
    public int Port { get; set; } = 9090;
}

public sealed class MonitoringConfig {
    public PingConfig Ping { get; set; } = new();
    public DiskConfig Disk { get; set; } = new();
    public RamConfig Ram { get; set; } = new();
    public MysqlConfig Mysql { get; set; } = new();
    public ProcessConfig Process { get; set; } = new();
    public CpuConfig Cpu { get; set; } = new();
    public QnapConfig Qnap { get; set; } = new();
    public ApplicationConfig Applications { get; set; } = new();
}

public sealed class PingConfig {
    public bool Enabled { get; set; } = true;
    [ConfigurationKeyName("interval_seconds")]
    public int IntervalSeconds { get; set; } = 60;
    public List<PingTargetConfig> Targets { get; set; } = new();
}

public sealed class PingTargetConfig {
    public string Name { get; set; } = "";
    public string Host { get; set; } = "";
}

public sealed class DiskConfig {
    public bool Enabled { get; set; } = true;
    [ConfigurationKeyName("interval_seconds")]
    public int IntervalSeconds { get; set; } = 300;
    public List<string> Drives { get; set; } = new();
}

public sealed class ProcessConfig {
    public bool Enabled { get; set; } = true;
    [ConfigurationKeyName("interval_seconds")]
    public int IntervalSeconds { get; set; } = 10;
}

public sealed class RamConfig {
    public bool Enabled { get; set; } = true;
    [ConfigurationKeyName("interval_seconds")]
    public int IntervalSeconds { get; set; } = 10;
}

public sealed class MysqlConfig {
    public bool Enabled { get; set; } = false;
    [ConfigurationKeyName("interval_seconds")]
    public int IntervalSeconds { get; set; } = 30;
    [ConfigurationKeyName("connection_string")]
    public string ConnectionString { get; set; } = "";
}

public sealed class CpuConfig {
    public bool Enabled { get; set; } = true;
    [ConfigurationKeyName("interval_seconds")]
    public int IntervalSeconds { get; set; } = 5;
}


public sealed class QnapConfig {
    public bool Enabled { get; set; } = false;

    [ConfigurationKeyName("interval_seconds")]
    public int IntervalSeconds { get; set; } = 60;

    [ConfigurationKeyName("timeout_ms")]
    public int TimeoutMs { get; set; } = 3000;

    public List<QnapDeviceConfig> Devices { get; set; } = new();
}

public sealed class QnapDeviceConfig {
    public string Name { get; set; } = string.Empty;
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 161;
    public string Community { get; set; } = string.Empty;

    [ConfigurationKeyName("expected_disks")]
    public List<int> ExpectedDisks { get; set; } = new();
    [ConfigurationKeyName("expected_raid_count")]
    public int? ExpectedRaidCount { get; set; }

    [ConfigurationKeyName("expected_pool_count")]
    public int? ExpectedPoolCount { get; set; }

    [ConfigurationKeyName("expected_volume_count")]
    public int? ExpectedVolumeCount { get; set; }
}

public sealed class ApplicationConfig {
    public bool Enabled { get; set; } = false;

    [ConfigurationKeyName("interval_seconds")]
    public int IntervalSeconds { get; set; } = 10;

    public List<string> Targets { get; set; } = new();
}
