using System.Diagnostics;
using PrometheusAgent.Configuration;
using PrometheusAgent.Metrics;

namespace PrometheusAgent.Services;

public sealed class ApplicationMonitor : IMonitor {
    private readonly ApplicationConfig _config;

    private readonly Dictionary<string, CpuSample> _previousSamples = new();

    private sealed record CpuSample(
        int ProcessId,
        DateTime StartTime,
        TimeSpan ProcessorTime,
        long Timestamp
    );

    public ApplicationMonitor(ApplicationConfig config) {
        _config = config;
    }

    public void Start(CancellationToken cancellationToken) {
        _ = Task.Run(() => RunAsync(cancellationToken), cancellationToken);
    }

    private async Task RunAsync(CancellationToken cancellationToken) {
        while (!cancellationToken.IsCancellationRequested) {
            foreach (var target in _config.Targets) {
                if (cancellationToken.IsCancellationRequested)
                    return;

                if (!string.IsNullOrWhiteSpace(target))
                    CheckApplication(target);
            }

            await Task.Delay(
                TimeSpan.FromSeconds(Math.Max(1, _config.IntervalSeconds)),
                cancellationToken
            );
        }
    }

    private void CheckApplication(string target) {
        var name = NormalizeProcessName(target);
        Process[] processes = Array.Empty<Process>();

        try {
            processes = Process.GetProcessesByName(name);

            MetricDefinitions.ApplicationInstanceCount
                .WithLabels(name).Set(processes.Length);

            MetricDefinitions.ApplicationUp
                .WithLabels(name).Set(processes.Length > 0 ? 1 : 0);

            if (processes.Length != 1) {
                InvalidateResourceMetrics(name);
                return;
            }

            var process = processes[0];

            MetricDefinitions.ApplicationMemory
                .WithLabels(name).Set(process.WorkingSet64);

            var startTime = process.StartTime.ToUniversalTime();

            MetricDefinitions.ApplicationUptime
                .WithLabels(name)
                .Set(Math.Max(0, (DateTime.UtcNow - startTime).TotalSeconds));

            UpdateCpuUsage(name, process, startTime);
        }
        catch (Exception ex) {
            MetricDefinitions.ApplicationUp
                .WithLabels(name).Set(double.NaN);

            MetricDefinitions.ApplicationInstanceCount
                .WithLabels(name).Set(double.NaN);

            InvalidateResourceMetrics(name);

            Console.Error.WriteLine(
                $"[ApplicationMonitor] {name}: {ex.Message}"
            );
        }
        finally {
            foreach (var process in processes)
                process.Dispose();
        }
    }

    private void UpdateCpuUsage(
        string name,
        Process process,
        DateTime startTime
    ) {
        var current = new CpuSample(
            process.Id,
            startTime,
            process.TotalProcessorTime,
            Stopwatch.GetTimestamp()
        );

        double cpuUsage = double.NaN;

        if (_previousSamples.TryGetValue(name, out var previous)
            && previous.ProcessId == current.ProcessId
            && previous.StartTime == current.StartTime) {

            var elapsedSeconds = Stopwatch.GetElapsedTime(
                previous.Timestamp,
                current.Timestamp
            ).TotalSeconds;

            var cpuSeconds = (
                current.ProcessorTime - previous.ProcessorTime
            ).TotalSeconds;

            if (elapsedSeconds > 0 && cpuSeconds >= 0) {
                cpuUsage = 100.0 * cpuSeconds /
                    (elapsedSeconds * Environment.ProcessorCount);
            }
        }

        _previousSamples[name] = current;

        MetricDefinitions.ApplicationCpuUsage
            .WithLabels(name).Set(cpuUsage);
    }

    private void InvalidateResourceMetrics(string name) {
        _previousSamples.Remove(name);

        MetricDefinitions.ApplicationMemory
            .WithLabels(name).Set(double.NaN);

        MetricDefinitions.ApplicationCpuUsage
            .WithLabels(name).Set(double.NaN);

        MetricDefinitions.ApplicationUptime
            .WithLabels(name).Set(double.NaN);
    }

    private static string NormalizeProcessName(string target) {
        var name = target.Trim();

        if (OperatingSystem.IsWindows()
            && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) {
            name = name[..^4];
        }

        return name;
    }
}
