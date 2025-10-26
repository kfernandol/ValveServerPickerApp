using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Hosting;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using ValveServerPicker.Enums;
using ValveServerPicker.Models;
using ValveServerPicker.Services;

namespace ValveServerPicker.ViewModels
{
    public partial class MainViewModel : BaseWindowViewModel, IDisposable
    {
        private readonly ISteamServerService _steamServerService;
        private readonly IPingService _pingService;
        private readonly IDispatcherService _dispatcherService;
        private readonly IFirewallService _firewallService;
        private CancellationTokenSource _cancellationTokenSource;
        private int _lastLoadedGameIndex = -1; // Para evitar cargas duplicadas

        // Game configuration
        private readonly Dictionary<int, int> _gameAppIds = new()
        {
            { 0, 440 },  // Team Fortress 2
            { 1, 730 }   // Counter-Strike 2
        };

        [ObservableProperty]
        private ObservableCollection<ServerItem> _servers = new();

        [ObservableProperty]
        private ObservableCollection<ServerItem> _filteredServers = new();

        [ObservableProperty]
        private string _searchText = string.Empty;

        [ObservableProperty]
        private string _selectedRegion = "All Regions";

        [ObservableProperty]
        private int _selectedGameIndex = 0; // TF2 selected by default

        [ObservableProperty]
        private bool _isServiceActive = true;

        [ObservableProperty]
        private bool _isLoading = false;

        [ObservableProperty]
        private string _version = "1.0.0";

        [ObservableProperty]
        private string _loadingMessage = "Loading servers...";

        // Available regions based on loaded servers
        public List<string> AvailableRegions
        {
            get
            {
                var regions = new List<string> { "All Regions" };
                regions.AddRange(Servers.Select(s => s.Region).Distinct().OrderBy(r => r));
                return regions;
            }
        }

        public int SelectedServersCount => Servers.Count(s => s.IsSelected);
        public string StatusText => IsServiceActive ? "Active" : "Inactive";
        public bool RequiresAdminPrivileges => !_firewallService.IsRunningAsAdministrator();



        public MainViewModel(ISteamServerService steamServerService, IPingService pingService,
                           IDispatcherService dispatcherService, IFirewallService firewallService)
        {
            _steamServerService = steamServerService;
            _pingService = pingService;
            _dispatcherService = dispatcherService;
            _firewallService = firewallService;
            _cancellationTokenSource = new CancellationTokenSource();

            // Subscribe to ping updates
            _pingService.ServerPingUpdated += OnServerPingUpdated;

            // Subscribe to server selection changes for firewall management
            ServerItem.SelectionChanged += OnServerSelectionChanged;
        }


        public async Task InitializeAsync()
        {
            Debug.WriteLine("🚀 Initializing application...");

            // Show loader for initial load
            await LoadServersWithLoader();

            Debug.WriteLine("✅ Application initialization complete");
        }

        private async Task RestoreFirewallStateAsync()
        {
            try
            {
                if (!_firewallService.IsRunningAsAdministrator())
                {
                    Debug.WriteLine("⚠️ Cannot restore firewall state - admin privileges required");
                    Debug.WriteLine("🆕 Setting all servers as available (no admin = no firewall blocks)");

                    // Without admin privileges, no firewall rules can exist, so all servers are available
                    await _dispatcherService.InvokeOnUIThreadAsync(() =>
                    {
                        foreach (var server in Servers)
                        {
                            server.IsSelected = true; // All available since no firewall blocking is possible
                        }
                    });

                    return;
                }

                Debug.WriteLine("🔍 Checking for existing firewall rules to restore state...");

                // Check if there are existing firewall rules for the current game
                var blockedIPs = await _firewallService.GetCurrentlyBlockedIPsAsync(SelectedGameIndex);

                if (blockedIPs.Any())
                {
                    Debug.WriteLine($"✅ Found existing firewall rules with {blockedIPs.Count} blocked IPs");

                    // Determine which servers are currently blocked
                    var blockedServers = await _firewallService.GetCurrentlyBlockedServersAsync(Servers.ToList(), SelectedGameIndex);

                    if (blockedServers.Any())
                    {
                        Debug.WriteLine($"🔄 Restoring firewall state: {blockedServers.Count} servers are being blocked");

                        // Create sets for efficient lookup
                        var blockedServerNames = blockedServers.Select(s => s.Name).ToHashSet();
                        var blockedServerCodes = blockedServers.Select(s => s.ServerCode).ToHashSet();
                        var blockedServerLocations = blockedServers.Select(s => s.Location).ToHashSet();

                        await _dispatcherService.InvokeOnUIThreadAsync(() =>
                        {
                            var availableServers = 0;
                            var blockedCount = 0;

                            foreach (var server in Servers)
                            {
                                // Check if this server is currently being blocked by firewall rules
                                var isCurrentlyBlocked = blockedServerNames.Contains(server.Name) ||
                                                       blockedServerCodes.Contains(server.ServerCode) ||
                                                       blockedServerLocations.Contains(server.Location) ||
                                                       ServerIPsMatchBlocked(server, blockedIPs);

                                // Selected = Available (NOT blocked)
                                // Not Selected = Blocked by firewall
                                server.IsSelected = !isCurrentlyBlocked;

                                if (isCurrentlyBlocked)
                                {
                                    blockedCount++;
                                    Debug.WriteLine($"  🚫 Blocked by firewall: {server.Name} ({server.Location})");
                                }
                                else
                                {
                                    availableServers++;
                                    Debug.WriteLine($"  ✅ Available (selected): {server.Name} ({server.Location})");
                                }
                            }

                            Debug.WriteLine($"📊 Restoration summary: {availableServers} available, {blockedCount} blocked by firewall");
                        });

                        var selectedCount = Servers.Count(s => s.IsSelected);
                        var totalBlocked = Servers.Count - selectedCount;

                        Debug.WriteLine($"🎉 Firewall state restored successfully:");
                        Debug.WriteLine($"   Available servers (selected): {selectedCount}");
                        Debug.WriteLine($"   Blocked servers (not selected): {totalBlocked}");
                        Debug.WriteLine($"   Total servers: {Servers.Count}");

                        OnPropertyChanged(nameof(SelectedServersCount));
                    }
                    else
                    {
                        Debug.WriteLine("⚠️ Found firewall rules but couldn't match them to current servers");
                        Debug.WriteLine("🔧 This might happen if server data changed since last run");
                        Debug.WriteLine("🆕 Defaulting to all servers available");

                        // Can't match existing rules to current servers, assume all are available
                        await _dispatcherService.InvokeOnUIThreadAsync(() =>
                        {
                            foreach (var server in Servers)
                            {
                                server.IsSelected = true; // Default to available
                            }
                        });
                    }
                }
                else
                {
                    Debug.WriteLine("✅ No existing firewall rules found - all servers available");
                    Debug.WriteLine("🆕 No blocking rules = all servers available for selection");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"❌ Error restoring firewall state: {ex.Message}");
                Debug.WriteLine("🆕 Error occurred - defaulting to all servers available");

                // On error, default to all servers being available
                await _dispatcherService.InvokeOnUIThreadAsync(() =>
                {
                    foreach (var server in Servers)
                    {
                        server.IsSelected = true;
                    }
                });
            }
        }


        // MÉTODO PARA EL EVENTO SelectionChanged
        [RelayCommand]
        private async Task ChangeGame(int gameIndex)
        {
            Debug.WriteLine($"Game index changed to: {gameIndex}");
            await LoadServersWithLoader();

            OnIsServiceActiveChanged(IsServiceActive);
        }


        private async Task LoadServersWithLoader()
        {
            // Set loading message based on selected game
            var gameName = SelectedGameIndex == 0 ? "Team Fortress 2" : "Counter-Strike 2";
            LoadingMessage = $"Loading {gameName} servers...";

            Debug.WriteLine($"Starting to load servers for: {gameName}");
            Debug.WriteLine($"Setting IsLoading = true");

            // Start loading immediately
            IsLoading = true;

            // Force UI update
            OnPropertyChanged(nameof(IsLoading));
            OnPropertyChanged(nameof(LoadingMessage));

            try
            {
                // Create a stopwatch to measure elapsed time
                var stopwatch = Stopwatch.StartNew();

                // Load servers (this might be fast or slow)
                await LoadServersForCurrentGame();

                stopwatch.Stop();
                var elapsedMs = stopwatch.ElapsedMilliseconds;
                Debug.WriteLine($"Loading took: {elapsedMs}ms");

                // Ensure minimum 1 second loading time
                var minimumLoadingTime = 1000; // 1 second

                if (elapsedMs < minimumLoadingTime)
                {
                    var remainingTime = minimumLoadingTime - (int)elapsedMs;
                    Debug.WriteLine($"Waiting additional {remainingTime}ms to reach minimum loading time");
                    await Task.Delay(remainingTime);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error in LoadServersWithLoader: {ex.Message}");
            }
            finally
            {
                Debug.WriteLine("Setting IsLoading = false");
                IsLoading = false;
                OnPropertyChanged(nameof(IsLoading));
            }
        }

        private async Task LoadServersForCurrentGame()
        {
            if (!_gameAppIds.TryGetValue(SelectedGameIndex, out var appId))
            {
                Debug.WriteLine($"❌ No AppID found for game index: {SelectedGameIndex}");
                return;
            }

            var gameName = SelectedGameIndex == 0 ? "Team Fortress 2" : "Counter-Strike 2";
            Debug.WriteLine($"📦 Loading servers for {gameName} (AppID: {appId})");

            // Stop current ping monitoring
            _pingService.StopPingMonitoring();

            try
            {
                var loadedServers = await _steamServerService.GetServersAsync(appId);
                Debug.WriteLine($"✅ Loaded {loadedServers.Count} servers for {gameName}");

                // Update on UI thread
                await _dispatcherService.InvokeOnUIThreadAsync(() =>
                {
                    Servers.Clear();

                    foreach (var server in loadedServers)
                    {
                        // Subscribe to property changes for selection count updates
                        server.PropertyChanged += (s, e) =>
                        {
                            if (e.PropertyName == nameof(ServerItem.IsSelected))
                            {
                                OnPropertyChanged(nameof(SelectedServersCount));
                            }
                        };

                        Servers.Add(server);
                    }

                    OnPropertyChanged(nameof(AvailableRegions));
                    SelectedRegion = "All Regions";
                    ApplyFilters();
                });

                Debug.WriteLine($"📋 Servers added to collection. Total: {Servers.Count}");

                // CRITICAL: Restore firewall state after servers are loaded
                await RestoreFirewallStateAsync();

                // Start ping monitoring for loaded servers only if service is active
                if (IsServiceActive)
                {
                    await _pingService.StartPingMonitoring(Servers, _cancellationTokenSource.Token);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"❌ Error loading servers: {ex.Message}");
                Debug.WriteLine($"Stack trace: {ex.StackTrace}");

                await _dispatcherService.InvokeOnUIThreadAsync(() =>
                {
                    Servers.Clear();
                    FilteredServers.Clear();
                });
            }
        }

        private void OnServerPingUpdated(object sender, ServerPingUpdatedEventArgs e)
        {
            // Update on UI thread using dispatcher service
            _dispatcherService.InvokeOnUIThread(() =>
            {
                e.Server.Ping = e.NewPing;
                e.Server.Status = e.NewStatus;
            });
        }

        private async void OnServerSelectionChanged(object sender, ServerItem changedServer)
        {
            // Update selected count
            OnPropertyChanged(nameof(SelectedServersCount));

            // Update firewall rules if service is active
            if (IsServiceActive)
            {
                Debug.WriteLine($"🔄 Server selection changed - updating firewall (Service active)");
                await UpdateFirewallRulesAsync();
            }
            else
            {
                Debug.WriteLine($"⏭️ Server selection changed but service inactive - no firewall action");
            }
        }

        [RelayCommand]
        private void FilterByRegion(string region)
        {
            SelectedRegion = region;
            ApplyFilters();
        }

        // OnIsServiceActiveChanged para ToggleSwitch
        partial void OnIsServiceActiveChanged(bool value)
        {
            Debug.WriteLine($"⚡ Service state changed: {!value} -> {value}");

            if (value)
            {
                Debug.WriteLine("🟢 Service activated - enabling servers, ping monitoring AND firewall");

                _dispatcherService.InvokeOnUIThread(() =>
                {
                    foreach (var server in Servers)
                    {
                        server.IsEnabled = true;
                    }
                    Debug.WriteLine($"✅ Enabled {Servers.Count} servers");
                });

                // Start ping monitoring
                _ = Task.Run(async () =>
                {
                    await _pingService.StartPingMonitoring(Servers, _cancellationTokenSource.Token);
                });

                // Activate firewall if servers are selected
                if (SelectedServersCount > 0)
                {
                    Debug.WriteLine("🛡️ Service active + Servers selected -> Activating firewall");
                    _ = Task.Run(async () => await UpdateFirewallRulesAsync());
                }
                else
                {
                    Debug.WriteLine("⚠️ Service active but no servers selected -> Firewall ready but no blocks");
                }
            }
            else
            {
                Debug.WriteLine("🔴 Service deactivated - disabling servers, stopping ping AND deactivating firewall");

                // Stop ping monitoring
                _pingService.StopPingMonitoring();

                // Remove firewall rules when service is deactivated
                Debug.WriteLine("🛡️ Service inactive -> Removing all firewall rules");
                _ = Task.Run(async () => await RemoveFirewallRulesAsync());

                // Clear ping data and disable servers
                _dispatcherService.InvokeOnUIThread(() =>
                {
                    foreach (var server in Servers)
                    {
                        server.Ping = 0;
                        server.Status = ServerStatus.Online;
                        server.IsEnabled = false;
                        server.IsSelected = false; // Clear selections when service is disabled
                    }
                    Debug.WriteLine($"🔒 Disabled and cleared selections for {Servers.Count} servers");
                });
            }

            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(SelectedServersCount));
        }

        private async Task UpdateFirewallRulesAsync()
        {
            if (!IsServiceActive)
            {
                Debug.WriteLine("⏭️ Skipping firewall update - service inactive");
                return;
            }

            try
            {
                var selectedServers = Servers.Where(s => s.IsSelected).ToList();
                var totalServers = Servers.Count;

                Debug.WriteLine($"🛡️ Updating firewall rules:");
                Debug.WriteLine($"   Selected servers: {selectedServers.Count}");
                Debug.WriteLine($"   Total servers: {totalServers}");
                Debug.WriteLine($"   Servers to block: {totalServers - selectedServers.Count}");

                if (selectedServers.Any())
                {
                    // Pass ALL servers for conflict analysis
                    var success = await _firewallService.CreateBlockingRulesAsync(Servers.ToList(), SelectedGameIndex);

                    if (success)
                    {
                        Debug.WriteLine($"✅ Firewall rules updated successfully");

                        // Log conflicts if any
                        var blockedEndpoints = _firewallService.GetCurrentlyBlockedEndpoints(SelectedGameIndex);
                        var actualBlocks = blockedEndpoints.Select(e => e.ServerName).Distinct().Count();
                        var expectedBlocks = totalServers - selectedServers.Count;

                        if (actualBlocks < expectedBlocks)
                        {
                            var conflicts = expectedBlocks - actualBlocks;
                            Debug.WriteLine($"⚠️ {conflicts} servers not blocked due to IP sharing conflicts");
                        }
                    }
                    else
                    {
                        Debug.WriteLine("❌ Failed to create firewall rules");
                    }
                }
                else
                {
                    // No servers selected - remove all blocking rules
                    Debug.WriteLine("🚫 No servers selected - removing firewall rules");
                    await RemoveFirewallRulesAsync();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"❌ Error updating firewall rules: {ex.Message}");
            }
        }

        private async Task RemoveFirewallRulesAsync()
        {
            try
            {
                Debug.WriteLine("🗑️ Removing firewall rules...");

                var success = await _firewallService.RemoveBlockingRulesAsync(SelectedGameIndex);

                if (success)
                {
                    Debug.WriteLine("✅ Firewall rules removed successfully");
                }
                else
                {
                    Debug.WriteLine("❌ Failed to remove firewall rules");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"❌ Error removing firewall rules: {ex.Message}");
            }
        }

        [RelayCommand]
        private void SelectAllServers()
        {
            foreach (var server in FilteredServers)
            {
                server.IsSelected = true;
            }
        }

        [RelayCommand]
        private void DeselectAllServers()
        {
            foreach (var server in FilteredServers)
            {
                server.IsSelected = false;
            }
        }

        private void ApplyFilters()
        {
            var filtered = Servers.AsEnumerable();

            // Apply search filter
            if (!string.IsNullOrWhiteSpace(SearchText))
            {
                filtered = filtered.Where(s =>
                    s.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
                    s.Location.Contains(SearchText, StringComparison.OrdinalIgnoreCase));
            }

            // Apply region filter
            if (SelectedRegion != "All Regions")
            {
                filtered = filtered.Where(s => s.Region == SelectedRegion);
            }

            FilteredServers.Clear();
            foreach (var server in filtered)
            {
                FilteredServers.Add(server);
            }
        }

        partial void OnSearchTextChanged(string value)
        {
            ApplyFilters();
        }

        public override void SetWindow(Window window)
        {
            base.SetWindow(window);

            if (window != null)
            {
                window.MaxHeight = System.Windows.SystemParameters.MaximizedPrimaryScreenHeight;
            }
        }

        public void Dispose()
        {
            Debug.WriteLine("🔄 Application is shutting down - cleaning up resources");

            // Unsubscribe from events
            ServerItem.SelectionChanged -= OnServerSelectionChanged;

            _pingService?.StopPingMonitoring();
            if (_pingService != null)
                _pingService.ServerPingUpdated -= OnServerPingUpdated;
            _cancellationTokenSource?.Dispose();

            Debug.WriteLine("✅ Application cleanup complete");
        }

        // Helper method to check if server IPs match blocked IPs
        private bool ServerIPsMatchBlocked(ServerItem server, List<string> blockedIPs)
        {
            var serverIPs = server.RelayIPs;
            return serverIPs.Any(ip => blockedIPs.Contains(ip));
        }
    }
}