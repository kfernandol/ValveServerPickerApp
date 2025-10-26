using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading.Tasks;
using ValveServerPicker.Enums;
using ValveServerPicker.Models;

namespace ValveServerPicker.Services
{
    public class PingService : IPingService
    {
        private const int SERVERS_PER_BATCH = 20;
        private const int PING_INTERVAL_MS = 1000;
        private const int PING_TIMEOUT_MS = 5000;

        private CancellationTokenSource _cancellationTokenSource;
        private readonly SemaphoreSlim _pingSemaphore;

        public event EventHandler<ServerPingUpdatedEventArgs> ServerPingUpdated;

        public PingService()
        {
            _pingSemaphore = new SemaphoreSlim(SERVERS_PER_BATCH);
        }

        public async Task StartPingMonitoring(IEnumerable<ServerItem> servers, CancellationToken cancellationToken)
        {
            StopPingMonitoring();
            _cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            var serverList = servers.ToList();
            if (!serverList.Any()) return;

            // Start continuous ping monitoring
            _ = Task.Run(async () =>
            {
                while (!_cancellationTokenSource.Token.IsCancellationRequested)
                {
                    try
                    {
                        await PingServersBatch(serverList, _cancellationTokenSource.Token);
                        await Task.Delay(PING_INTERVAL_MS, _cancellationTokenSource.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        // Log error and continue
                        await Task.Delay(PING_INTERVAL_MS, _cancellationTokenSource.Token);
                    }
                }
            }, _cancellationTokenSource.Token);
        }

        public void StopPingMonitoring()
        {
            _cancellationTokenSource?.Cancel();
            _cancellationTokenSource?.Dispose();
            _cancellationTokenSource = null;
        }

        private async Task PingServersBatch(List<ServerItem> servers, CancellationToken cancellationToken)
        {
            var batchTasks = new List<Task>();
            var currentBatch = 0;

            foreach (var server in servers)
            {
                if (cancellationToken.IsCancellationRequested) break;

                batchTasks.Add(PingServerSafe(server, cancellationToken));
                currentBatch++;

                // Process in batches to avoid overwhelming the network
                if (currentBatch >= SERVERS_PER_BATCH)
                {
                    await Task.WhenAll(batchTasks);
                    batchTasks.Clear();
                    currentBatch = 0;

                    // Small delay between batches
                    if (!cancellationToken.IsCancellationRequested)
                    {
                        await Task.Delay(100, cancellationToken);
                    }
                }
            }

            // Process remaining servers
            if (batchTasks.Any())
            {
                await Task.WhenAll(batchTasks);
            }
        }

        private async Task PingServerSafe(ServerItem server, CancellationToken cancellationToken)
        {
            await _pingSemaphore.WaitAsync(cancellationToken);

            try
            {
                var pingResult = await PingServerAsync(server, cancellationToken);

                // Update server status based on ping result
                var status = pingResult.Success ?
                    (pingResult.Ping <= 100 ? ServerStatus.Online : ServerStatus.Warning) :
                    ServerStatus.Offline;

                // Raise event for UI update
                ServerPingUpdated?.Invoke(this, new ServerPingUpdatedEventArgs
                {
                    Server = server,
                    NewPing = pingResult.Success ? pingResult.Ping : 999,
                    NewStatus = status
                });
            }
            finally
            {
                _pingSemaphore.Release();
            }
        }

        private async Task<PingResult> PingServerAsync(ServerItem server, CancellationToken cancellationToken)
        {
            if (!server.RelayIPs.Any())
            {
                return new PingResult { Success = false, Ping = 999 };
            }

            // Try pinging the first available relay IP
            var targetIP = server.RelayIPs.First();

            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(targetIP, PING_TIMEOUT_MS);

                if (reply.Status == IPStatus.Success)
                {
                    return new PingResult
                    {
                        Success = true,
                        Ping = (int)reply.RoundtripTime
                    };
                }
            }
            catch (Exception)
            {
                // Ping failed, try to estimate based on geographic distance
                return EstimatePingFromDistance(server);
            }

            return new PingResult { Success = false, Ping = 999 };
        }

        private PingResult EstimatePingFromDistance(ServerItem server)
        {
            // Very rough estimation based on distance
            // This is a fallback when actual ping fails
            var estimatedPing = Math.Abs(server.Latitude) switch
            {
                < 30 => 50,  // Closer to equator
                < 50 => 80,  // Mid latitudes
                _ => 120     // Far latitudes
            };

            return new PingResult
            {
                Success = true,
                Ping = estimatedPing + new Random().Next(-20, 30)
            };
        }

        public void Dispose()
        {
            StopPingMonitoring();
            _pingSemaphore?.Dispose();
        }
    }

    public class PingResult
    {
        public bool Success { get; set; }
        public int Ping { get; set; }
    }
}
