
using System.Globalization;
using MySqlConnector;
using Prometheus;

using PrometheusAgent.Configuration;
using PrometheusAgent.Metrics;

namespace PrometheusAgent.Services;

public sealed class MysqlMonitor : IMonitor {
    private readonly MysqlConfig _config;

    private static readonly Dictionary<string, Gauge> StatusMetrics =
        new(StringComparer.OrdinalIgnoreCase) {
            ["Threads_connected"] =
                MetricDefinitions.MysqlThreadsConnected,

            ["Threads_running"] =
                MetricDefinitions.MysqlThreadsRunning,

            ["Questions"] =
                MetricDefinitions.MysqlQuestionsTotal,

            ["Slow_queries"] =
                MetricDefinitions.MysqlSlowQueriesTotal,

            ["Uptime"] =
                MetricDefinitions.MysqlUptimeSeconds,

            ["Aborted_connects"] =
                MetricDefinitions.MysqlAbortedConnectsTotal,

            ["Innodb_buffer_pool_reads"] =
                MetricDefinitions.MysqlInnodbBufferPoolReadsTotal,

            ["Innodb_buffer_pool_read_requests"] =
                MetricDefinitions.MysqlInnodbBufferPoolReadRequestsTotal,

            ["Innodb_buffer_pool_bytes_data"] =
                MetricDefinitions.MysqlInnodbBufferPoolBytesData,

            ["Innodb_row_lock_waits"] =
                MetricDefinitions.MysqlInnodbRowLockWaitsTotal,

            ["Innodb_row_lock_time"] =
                MetricDefinitions.MysqlInnodbRowLockTimeMsTotal,

            ["Created_tmp_disk_tables"] =
                MetricDefinitions.MysqlCreatedTmpDiskTablesTotal,

            ["Created_tmp_tables"] =
                MetricDefinitions.MysqlCreatedTmpTablesTotal,

            ["Bytes_received"] =
                MetricDefinitions.MysqlBytesReceivedTotal,

            ["Bytes_sent"] =
                MetricDefinitions.MysqlBytesSentTotal
        };

    private static readonly Dictionary<string, Gauge> VariableMetrics =
        new(StringComparer.OrdinalIgnoreCase) {
            ["max_connections"] =
                MetricDefinitions.MysqlMaxConnections,

            ["innodb_buffer_pool_size"] =
                MetricDefinitions.MysqlInnodbBufferPoolSizeBytes,

            ["long_query_time"] =
                MetricDefinitions.MysqlLongQueryTimeSeconds
        };

    public MysqlMonitor(MysqlConfig config) {
        _config = config;
    }

    public void Start(CancellationToken cancellationToken) {
        _ = Task.Run(
            () => RunAsync(cancellationToken),
            cancellationToken);
    }

    private async Task RunAsync(
        CancellationToken cancellationToken) {
        while (!cancellationToken.IsCancellationRequested) {
            await UpdateMetricsAsync(cancellationToken);

            await Task.Delay(
                TimeSpan.FromSeconds(_config.IntervalSeconds),
                cancellationToken);
        }
    }

    private async Task UpdateMetricsAsync(
        CancellationToken cancellationToken) {
        try {
            await using var connection =
                new MySqlConnection(_config.ConnectionString);

            await connection.OpenAsync(cancellationToken);

            var statusValues = await ReadValuesAsync(
                connection,
                "SHOW GLOBAL STATUS",
                StatusMetrics.Keys,
                cancellationToken);

            var variableValues = await ReadValuesAsync(
                connection,
                "SHOW GLOBAL VARIABLES",
                VariableMetrics.Keys,
                cancellationToken);

            PublishMetrics(StatusMetrics, statusValues);
            PublishMetrics(VariableMetrics, variableValues);

            MetricDefinitions.MysqlUp.Set(1);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested) {
            throw;
        }
        catch (Exception ex) {
            MetricDefinitions.MysqlUp.Set(0);

            InvalidateMetrics();

            Console.WriteLine(
                $"[MySQL] Collection failed: {ex.Message}");
        }
    }

    private static async Task<Dictionary<string, double>>
        ReadValuesAsync(
            MySqlConnection connection,
            string statement,
            IEnumerable<string> names,
            CancellationToken cancellationToken) {
        var variableNames = string.Join(
            ", ",
            names.Select(name => $"'{name}'"));

        var sql =
            $"{statement} WHERE Variable_name IN ({variableNames});";

        var result = new Dictionary<string, double>(
            StringComparer.OrdinalIgnoreCase);

        await using var command =
            new MySqlCommand(sql, connection);

        command.CommandTimeout = 5;

        await using var reader =
            await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken)) {
            var name = reader.GetString("Variable_name");
            var rawValue = reader.GetString("Value");

            if (double.TryParse(
                rawValue,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var value)) {
                result[name] = value;
            }
        }

        return result;
    }

    private static void PublishMetrics(
        Dictionary<string, Gauge> metrics,
        Dictionary<string, double> values) {
        foreach (var (name, gauge) in metrics) {
            gauge.Set(
                values.TryGetValue(name, out var value)
                    ? value
                    : double.NaN);
        }
    }

    private static void InvalidateMetrics() {
        foreach (var gauge in StatusMetrics.Values)
            gauge.Set(double.NaN);

        foreach (var gauge in VariableMetrics.Values)
            gauge.Set(double.NaN);
    }
}
