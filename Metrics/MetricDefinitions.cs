using Prometheus;

namespace PrometheusAgent.Metrics;

public static class MetricDefinitions {
    public static readonly Gauge AgentProcessRamUsage = Prometheus.Metrics.CreateGauge(
        "agent_process_ram_usage_bytes",
        "RAM used by the Prometheus agent process.");

    public static readonly Gauge PingStatus = Prometheus.Metrics.CreateGauge(
        "ping_status",
        "Ping status. 1 = up, 0 = down.",
        new GaugeConfiguration { LabelNames = new[] { "name", "target" } });

    public static readonly Gauge PingLatency = Prometheus.Metrics.CreateGauge(
        "ping_latency_ms",
        "Ping latency in milliseconds.",
        new GaugeConfiguration { LabelNames = new[] { "name", "target" } });

    public static readonly Gauge DiskTotal = Prometheus.Metrics.CreateGauge(
        "disk_total_bytes",
        "Total disk space in bytes.",
        new GaugeConfiguration { LabelNames = new[] { "drive" } });

    public static readonly Gauge DiskFree = Prometheus.Metrics.CreateGauge(
        "disk_free_bytes",
        "Free disk space in bytes.",
        new GaugeConfiguration { LabelNames = new[] { "drive" } });

    public static readonly Gauge DiskUsedPercent = Prometheus.Metrics.CreateGauge(
        "disk_used_percent",
        "Used disk space percentage.",
        new GaugeConfiguration { LabelNames = new[] { "drive" } });

    public static readonly Gauge SystemRamTotal = Prometheus.Metrics.CreateGauge(
        "system_ram_total_bytes",
        "Total system RAM in bytes.");

    public static readonly Gauge SystemRamAvailable = Prometheus.Metrics.CreateGauge(
        "system_ram_available_bytes",
        "Available system RAM in bytes.");

    public static readonly Gauge SystemRamUsed = Prometheus.Metrics.CreateGauge(
        "system_ram_used_bytes",
        "Used system RAM in bytes.");

    public static readonly Gauge SystemRamUsedPercent = Prometheus.Metrics.CreateGauge(
        "system_ram_used_percent",
        "Used system RAM percentage.");

    public static readonly Gauge MysqlUp = Prometheus.Metrics.CreateGauge(
        "mysql_up",
        "MySQL availability. 1 = up, 0 = down.");

    public static readonly Gauge MysqlThreadsConnected = Prometheus.Metrics.CreateGauge(
        "mysql_threads_connected",
        "Current MySQL connected threads.");

    public static readonly Gauge MysqlQuestionsTotal = Prometheus.Metrics.CreateGauge(
        "mysql_questions_total",
        "Total number of statements executed by MySQL.");

    public static readonly Gauge MysqlSlowQueriesTotal = Prometheus.Metrics.CreateGauge(
        "mysql_slow_queries_total",
        "Total number of slow MySQL queries.");

    public static readonly Gauge MysqlUptimeSeconds = Prometheus.Metrics.CreateGauge(
        "mysql_uptime_seconds",
        "MySQL uptime in seconds.");

    public static readonly Gauge SystemCpuUsagePercent = Prometheus.Metrics.CreateGauge(
        "system_cpu_usage_percent",
        "Total system CPU usage percentage.");

    public static readonly Gauge QnapUp = Prometheus.Metrics.CreateGauge(
        "qnap_up",
        "QNAP SNMP availability. 1 = up, 0 = down.",
        new GaugeConfiguration {
            LabelNames = new[] { "nas", "target" }
        });

    public static readonly Gauge QnapDiskStatus = Prometheus.Metrics.CreateGauge(
        "qnap_disk_status",
        "Native QNAP physical disk status code.",
        new GaugeConfiguration {
            LabelNames = new[] { "nas", "target", "disk" }
        });

    public static readonly Gauge QnapDiskTemperature = Prometheus.Metrics.CreateGauge(
        "qnap_disk_temperature_celsius",
        "QNAP physical disk temperature in Celsius.",
        new GaugeConfiguration {
            LabelNames = new[] { "nas", "target", "disk" }
        });

    public static readonly Gauge QnapDiskSmartStatus = Prometheus.Metrics.CreateGauge(
        "qnap_disk_smart_status",
        "SMART status. 0 = healthy, 1 = warning, 2 = error, -1 = unknown.",
        new GaugeConfiguration {
            LabelNames = new[] { "nas", "target", "disk" }
        });

    public static readonly Gauge QnapDiskCapacity = Prometheus.Metrics.CreateGauge(
        "qnap_disk_capacity_bytes",
        "QNAP physical disk capacity in bytes.",
        new GaugeConfiguration {
            LabelNames = new[] { "nas", "target", "disk" }
        });

    public static readonly Gauge QnapDiskPresent = Prometheus.Metrics.CreateGauge(
        "qnap_disk_present",
        "Physical disk presence. 1 = installed, 0 = missing.",
        new GaugeConfiguration {
            LabelNames = new[] { "nas", "target", "disk" }
        });

    public static readonly Gauge QnapDiskExpected = Prometheus.Metrics.CreateGauge(
        "qnap_disk_expected",
        "Expected disk presence according to configuration.",
        new GaugeConfiguration {
            LabelNames = new[] { "nas", "target", "disk" }
        });

    public static readonly Gauge QnapRaidUp =
    Prometheus.Metrics.CreateGauge(
        "qnap_raid_up",
        "RAID collection availability. 1 = success, 0 = failure.",
        new GaugeConfiguration {
            LabelNames = new[] { "nas", "target" }
        }
    );

    public static readonly Gauge QnapRaidCount =
        Prometheus.Metrics.CreateGauge(
            "qnap_raid_count",
            "Number of discovered RAID groups.",
            new GaugeConfiguration {
                LabelNames = new[] { "nas", "target" }
            }
        );

    public static readonly Gauge QnapRaidExpectedCount =
        Prometheus.Metrics.CreateGauge(
            "qnap_raid_expected_count",
            "Expected number of RAID groups.",
            new GaugeConfiguration {
                LabelNames = new[] { "nas", "target" }
            }
        );

    public static readonly Gauge QnapRaidStatus =
        Prometheus.Metrics.CreateGauge(
            "qnap_raid_status",
            "RAID status. -1 = unknown, 0 = healthy, " +
            "1 = degraded, 2 = rebuilding, 3 = failed.",
            new GaugeConfiguration {
                LabelNames = new[] { "nas", "target", "raid" }
            }
        );

    public static readonly Gauge QnapRaidCapacity =
        Prometheus.Metrics.CreateGauge(
            "qnap_raid_capacity_bytes",
            "RAID group capacity in bytes.",
            new GaugeConfiguration {
                LabelNames = new[] { "nas", "target", "raid" }
            }
        );

    public static readonly Gauge QnapRaidFree =
        Prometheus.Metrics.CreateGauge(
            "qnap_raid_free_bytes",
            "RAID group free space in bytes.",
            new GaugeConfiguration {
                LabelNames = new[] { "nas", "target", "raid" }
            }
        );

    public static readonly Gauge QnapRaidInfo =
        Prometheus.Metrics.CreateGauge(
            "qnap_raid_info",
            "RAID group metadata and native QNAP status.",
            new GaugeConfiguration {
                LabelNames = new[] {
                "nas", "target", "raid", "level", "status"
                }
            }
        );

    public static readonly QnapStorageMetrics QnapPool =
    new("pool",
        "Native QNAP pool status. " +
        "0 = ready, -1 = warning, " +
        "-2 = not ready, -3 = error.");

    public static readonly QnapStorageMetrics QnapVolume =
        new("volume",
            "Normalized volume status. " +
            "-1 = unknown, 0 = ready, " +
            "1 = warning, 2 = unavailable, 3 = error.");

    public static readonly Gauge QnapVolumeInfo =
    Prometheus.Metrics.CreateGauge(
        "qnap_volume_info",
        "Volume metadata and native QNAP status.",
        new GaugeConfiguration {
            LabelNames = new[] {
                "nas", "target", "volume", "name", "status"
            }
        });

    public static readonly Gauge QnapVolumeThin =
        Prometheus.Metrics.CreateGauge(
            "qnap_volume_thin",
            "Thin provisioning enabled. 1 = yes, 0 = no.",
            new GaugeConfiguration {
                LabelNames = new[] {
                "nas", "target", "volume"
                }
            });

    public static readonly Gauge QnapVolumeSsdCache =
        Prometheus.Metrics.CreateGauge(
            "qnap_volume_ssd_cache",
            "SSD cache enabled. 1 = yes, 0 = no.",
            new GaugeConfiguration {
                LabelNames = new[] {
                "nas", "target", "volume"
                }
            });

    // MySQL - Connections

    public static readonly Gauge MysqlThreadsRunning =
        Prometheus.Metrics.CreateGauge(
            "mysql_threads_running",
            "Number of MySQL threads actively executing.");

    public static readonly Gauge MysqlMaxConnections =
        Prometheus.Metrics.CreateGauge(
            "mysql_max_connections",
            "Maximum permitted MySQL connections.");

    public static readonly Gauge MysqlAbortedConnectsTotal =
        Prometheus.Metrics.CreateGauge(
            "mysql_aborted_connects_total",
            "Cumulative failed MySQL connection attempts.");


    // MySQL - InnoDB buffer pool

    public static readonly Gauge MysqlInnodbBufferPoolReadsTotal =
        Prometheus.Metrics.CreateGauge(
            "mysql_innodb_buffer_pool_reads_total",
            "Cumulative InnoDB reads requiring disk access.");

    public static readonly Gauge MysqlInnodbBufferPoolReadRequestsTotal =
        Prometheus.Metrics.CreateGauge(
            "mysql_innodb_buffer_pool_read_requests_total",
            "Cumulative logical InnoDB read requests.");

    public static readonly Gauge MysqlInnodbBufferPoolBytesData =
        Prometheus.Metrics.CreateGauge(
            "mysql_innodb_buffer_pool_bytes_data",
            "Bytes occupied by data in the InnoDB buffer pool.");

    public static readonly Gauge MysqlInnodbBufferPoolSizeBytes =
        Prometheus.Metrics.CreateGauge(
            "mysql_innodb_buffer_pool_size_bytes",
            "Configured InnoDB buffer pool size in bytes.");


    // MySQL - Lock contention

    public static readonly Gauge MysqlInnodbRowLockWaitsTotal =
        Prometheus.Metrics.CreateGauge(
            "mysql_innodb_row_lock_waits_total",
            "Cumulative InnoDB row lock waits.");

    public static readonly Gauge MysqlInnodbRowLockTimeMsTotal =
        Prometheus.Metrics.CreateGauge(
            "mysql_innodb_row_lock_time_ms_total",
            "Cumulative InnoDB row lock waiting time in milliseconds.");


    // MySQL - Temporary tables

    public static readonly Gauge MysqlCreatedTmpDiskTablesTotal =
        Prometheus.Metrics.CreateGauge(
            "mysql_created_tmp_disk_tables_total",
            "Cumulative internal temporary tables created on disk.");

    public static readonly Gauge MysqlCreatedTmpTablesTotal =
        Prometheus.Metrics.CreateGauge(
            "mysql_created_tmp_tables_total",
            "Cumulative internal temporary tables created.");


    // MySQL - Query configuration

    public static readonly Gauge MysqlLongQueryTimeSeconds =
        Prometheus.Metrics.CreateGauge(
            "mysql_long_query_time_seconds",
            "Global MySQL slow query threshold in seconds.");


    // MySQL - Network traffic

    public static readonly Gauge MysqlBytesReceivedTotal =
        Prometheus.Metrics.CreateGauge(
            "mysql_bytes_received_total",
            "Cumulative bytes received by MySQL.");

    public static readonly Gauge MysqlBytesSentTotal =
        Prometheus.Metrics.CreateGauge(
            "mysql_bytes_sent_total",
            "Cumulative bytes sent by MySQL.");

    public sealed class QnapStorageMetrics {
        public Gauge Up { get; }
        public Gauge Count { get; }
        public Gauge ExpectedCount { get; }
        public Gauge Status { get; }
        public Gauge Capacity { get; }
        public Gauge Free { get; }

        public QnapStorageMetrics(
            string resource,
            string statusDescription) {
            var prefix = $"qnap_{resource}";

            var deviceLabels = new[] { "nas", "target" };
            var resourceLabels = new[] { "nas", "target", resource };

            Up = Prometheus.Metrics.CreateGauge(
                $"{prefix}_up",
                $"{resource} collection availability.",
                new GaugeConfiguration {
                    LabelNames = deviceLabels
                });

            Count = Prometheus.Metrics.CreateGauge(
                $"{prefix}_count",
                $"Number of discovered {resource} resources.",
                new GaugeConfiguration {
                    LabelNames = deviceLabels
                });

            ExpectedCount = Prometheus.Metrics.CreateGauge(
                $"{prefix}_expected_count",
                $"Expected number of {resource} resources.",
                new GaugeConfiguration {
                    LabelNames = deviceLabels
                });

            Status = Prometheus.Metrics.CreateGauge(
                $"{prefix}_status",
                statusDescription,
                new GaugeConfiguration {
                    LabelNames = resourceLabels
                });

            Capacity = Prometheus.Metrics.CreateGauge(
                $"{prefix}_capacity_bytes",
                $"{resource} capacity in bytes.",
                new GaugeConfiguration {
                    LabelNames = resourceLabels
                });

            Free = Prometheus.Metrics.CreateGauge(
                $"{prefix}_free_bytes",
                $"{resource} free space in bytes.",
                new GaugeConfiguration {
                    LabelNames = resourceLabels
                });
        }
    }

    public static readonly Gauge ApplicationUp =
    Prometheus.Metrics.CreateGauge(
        "application_up",
        "Whether the application is running.",
        new GaugeConfiguration {
            LabelNames = new[] { "application" }
        });

    public static readonly Gauge ApplicationInstanceCount =
        Prometheus.Metrics.CreateGauge(
            "application_instance_count",
            "Number of running application instances.",
            new GaugeConfiguration {
                LabelNames = new[] { "application" }
            });

    public static readonly Gauge ApplicationMemory =
        Prometheus.Metrics.CreateGauge(
            "application_memory_bytes",
            "Application working set memory in bytes.",
            new GaugeConfiguration {
                LabelNames = new[] { "application" }
            });

    public static readonly Gauge ApplicationCpuUsage =
        Prometheus.Metrics.CreateGauge(
            "application_cpu_usage_percent",
            "Application CPU utilization as a percentage of total system CPU capacity.",
            new GaugeConfiguration {
                LabelNames = new[] { "application" }
            });

    public static readonly Gauge ApplicationUptime =
        Prometheus.Metrics.CreateGauge(
            "application_uptime_seconds",
            "Application uptime in seconds.",
            new GaugeConfiguration {
                LabelNames = new[] { "application" }
            });
}
