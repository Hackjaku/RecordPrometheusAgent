using PrometheusAgent.Configuration;

namespace PrometheusAgent.Services;

public sealed partial class QnapMonitor : IMonitor {

    private readonly QnapConfig _config;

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
}
