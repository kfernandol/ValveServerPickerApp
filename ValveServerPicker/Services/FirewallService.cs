using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Principal;
using System.Threading.Tasks;
using ValveServerPicker.Models;
using WindowsFirewallHelper;
using WindowsFirewallHelper.Addresses;
using WindowsFirewallHelper.FirewallRules;

namespace ValveServerPicker.Services
{
    public class FirewallService : IFirewallService
    {
        private readonly Dictionary<int, GameConfig> _gameConfigs = new()
        {
            { 0, new GameConfig
                {
                    Name = "TF2",
                    FolderName = "Team Fortress 2",
                    ExecutableName = "tf_win64.exe",
                    ExecutableName2 = "tf.exe"
                }
            },
            { 1, new GameConfig
                {
                    Name = "CS2",
                    FolderName = "Counter-Strike 2",
                    FolderAlternative = "Counter-Strike Global Offensive",
                    ExecutableName = "cs2.exe"
                }
            },
        };

        // Store current blocking state by region for analysis
        private Dictionary<int, Dictionary<string, List<ServerEndpoint>>> _currentlyBlockedEndpointsByRegion = new();

        // Track current firewall state by region to avoid unnecessary operations
        private Dictionary<int, Dictionary<string, RegionalFirewallState>> _currentRegionalFirewallState = new();

        public bool IsRunningAsAdministrator()
        {
            try
            {
                var identity = WindowsIdentity.GetCurrent();
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error checking administrator privileges: {ex.Message}");
                return false;
            }
        }

        public async Task<string> FindGameExecutableAsync(int gameIndex)
        {
            var foundExecutables = await FindAllGameExecutablesAsync(gameIndex);
            return foundExecutables.FirstOrDefault();
        }

        private async Task<List<string>> FindAllGameExecutablesAsync(int gameIndex)
        {
            if (!_gameConfigs.TryGetValue(gameIndex, out var gameConfig))
            {
                Debug.WriteLine($"Unknown game index: {gameIndex}");
                return new List<string>();
            }

            Debug.WriteLine($"Searching for {gameConfig.Name} executables...");

            var foundExecutables = new List<string>();

            var drives = DriveInfo.GetDrives()
                .Where(d => d.IsReady && d.DriveType == DriveType.Fixed)
                .Select(d => d.RootDirectory.FullName)
                .ToList();

            Debug.WriteLine($"Searching in drives: {string.Join(", ", drives)}");

            foreach (var drivePath in drives)
            {
                var searchPaths = GetGameSearchPaths(drivePath, gameConfig.FolderName);

                if (!string.IsNullOrEmpty(gameConfig.FolderAlternative))
                {
                    searchPaths.AddRange(GetGameSearchPaths(drivePath, gameConfig.FolderAlternative));
                }

                foreach (var searchPath in searchPaths)
                {
                    var primaryExecutablePath = Path.Combine(searchPath, gameConfig.ExecutableName);
                    if (File.Exists(primaryExecutablePath) && !foundExecutables.Contains(primaryExecutablePath))
                    {
                        Debug.WriteLine($"Found {gameConfig.Name} primary executable at: {primaryExecutablePath}");
                        foundExecutables.Add(primaryExecutablePath);
                    }

                    if (!string.IsNullOrEmpty(gameConfig.ExecutableName2))
                    {
                        var secondaryExecutablePath = Path.Combine(searchPath, gameConfig.ExecutableName2);
                        if (File.Exists(secondaryExecutablePath) && !foundExecutables.Contains(secondaryExecutablePath))
                        {
                            Debug.WriteLine($"Found {gameConfig.Name} secondary executable at: {secondaryExecutablePath}");
                            foundExecutables.Add(secondaryExecutablePath);
                        }
                    }
                }
            }

            Debug.WriteLine($"Found {foundExecutables.Count} executables for {gameConfig.Name}");
            return foundExecutables;
        }

        private List<string> GetGameSearchPaths(string drivePath, string gameFolderName)
        {
            return new List<string>
            {
                Path.Combine(drivePath, "Program Files (x86)", "Steam", "steamapps", "common", gameFolderName),
                Path.Combine(drivePath, "Program Files (x86)", "Steam", "steamapps", "common", gameFolderName, "game", "bin", "win64"),
                Path.Combine(drivePath, "SteamLibrary", "steamapps", "common", gameFolderName),
                Path.Combine(drivePath, "SteamLibrary", "steamapps", "common", gameFolderName, "game", "bin", "win64")
            };
        }

        // Helper method to generate consistent rule name patterns
        private string GetRuleNamePattern(GameConfig gameConfig, string region, bool includeExecSuffix = false)
        {
            var baseName = $"ValveServerPicker - {gameConfig.Name}";
            if (includeExecSuffix)
            {
                return $"{baseName} - {region}"; // Will match both primary and Exec2, Exec3, etc.
            }
            return $"{baseName} - {region}";
        }

        public async Task<bool> CreateBlockingRulesAsync(List<ServerItem> allServers, int gameIndex)
        {
            if (!IsRunningAsAdministrator())
            {
                Debug.WriteLine("Administrator privileges required to create firewall rules");
                return false;
            }

            try
            {
                var gameConfig = _gameConfigs[gameIndex];
                var foundExecutables = await FindAllGameExecutablesAsync(gameIndex);

                if (!foundExecutables.Any())
                {
                    Debug.WriteLine($"Cannot create firewall rules: {gameConfig.Name} executables not found");
                    return false;
                }

                // Get servers to block (all except selected)
                var selectedServers = allServers.Where(s => s.IsSelected).ToList();
                var serversToBlock = allServers.Except(selectedServers).ToList();

                Debug.WriteLine($"Creating regional firewall rules for {gameConfig.Name}:");
                Debug.WriteLine($"  Selected servers: {selectedServers.Count}");
                Debug.WriteLine($"  Servers to block: {serversToBlock.Count}");

                // Group servers to block by region
                var serversByRegion = serversToBlock.GroupBy(s => s.Region).ToDictionary(g => g.Key, g => g.ToList());

                // Create current regional state snapshot
                var newRegionalStates = new Dictionary<string, RegionalFirewallState>();
                foreach (var region in serversByRegion.Keys)
                {
                    var regionServers = serversByRegion[region];
                    newRegionalStates[region] = new RegionalFirewallState
                    {
                        ServersToBlock = regionServers.Select(s => s.Name).ToHashSet(),
                        ServerCount = regionServers.Count
                    };
                }

                // Get current regional states for this game
                if (!_currentRegionalFirewallState.ContainsKey(gameIndex))
                {
                    _currentRegionalFirewallState[gameIndex] = new Dictionary<string, RegionalFirewallState>();
                }

                var currentGameStates = _currentRegionalFirewallState[gameIndex];

                // Check which regions need updates
                var regionsToUpdate = new List<string>();
                var regionsToRemove = new List<string>();

                // Find regions that changed or are new
                foreach (var region in newRegionalStates.Keys)
                {
                    if (!currentGameStates.ContainsKey(region) || !currentGameStates[region].Equals(newRegionalStates[region]))
                    {
                        regionsToUpdate.Add(region);
                        Debug.WriteLine($"  Region {region} needs update: {newRegionalStates[region].ServerCount} servers to block");
                    }
                }

                // Find regions that no longer have blocked servers
                foreach (var region in currentGameStates.Keys)
                {
                    if (!newRegionalStates.ContainsKey(region))
                    {
                        regionsToRemove.Add(region);
                        Debug.WriteLine($"  Region {region} needs removal: no longer has blocked servers");
                    }
                }

                // Remove rules for regions that no longer need blocking
                foreach (var region in regionsToRemove)
                {
                    await RemoveRegionalBlockingRulesAsync(gameIndex, region);
                }

                if (!serversToBlock.Any())
                {
                    Debug.WriteLine("No servers to block - all servers are selected");
                    _currentlyBlockedEndpointsByRegion[gameIndex] = new Dictionary<string, List<ServerEndpoint>>();
                    _currentRegionalFirewallState[gameIndex] = new Dictionary<string, RegionalFirewallState>();
                    return true;
                }

                bool allRulesCreated = true;

                // Create or update rules for each region that needs it
                foreach (var region in regionsToUpdate)
                {
                    var regionServers = serversByRegion[region];

                    // Remove existing rules for this region first
                    await RemoveRegionalBlockingRulesAsync(gameIndex, region);

                    // Generate consolidated IPs and ports for this region
                    var (uniquePorts, consolidatedIPs) = ConsolidateIPsAndPortsForRegion(regionServers, allServers);

                    if (!uniquePorts.Any() || !consolidatedIPs.Any())
                    {
                        Debug.WriteLine($"No valid ports or IPs to block for region {region}");
                        continue;
                    }

                    Debug.WriteLine($"Creating firewall rules for region {region}:");
                    Debug.WriteLine($"  Servers: {regionServers.Count}");
                    Debug.WriteLine($"  IPs: {consolidatedIPs.Count}");
                    Debug.WriteLine($"  Ports: {uniquePorts.Count}");

                    // Create rules for each executable
                    for (int execIndex = 0; execIndex < foundExecutables.Count; execIndex++)
                    {
                        var executablePath = foundExecutables[execIndex];
                        var executableName = Path.GetFileNameWithoutExtension(executablePath);

                        // Generate rule name with region and server names
                        var serverNames = string.Join(", ", regionServers.Select(s => s.Name));

                        var baseRuleName = $"ValveServerPicker - {gameConfig.Name}";
                        var ruleName = execIndex == 0
                            ? $"{baseRuleName} - {region} ({serverNames})"
                            : $"{baseRuleName} Exec{execIndex + 1} - {region} ({serverNames})";

                        try
                        {
                            var rule = new FirewallWASRule(
                                ruleName,
                                FirewallAction.Block,
                                FirewallDirection.Outbound,
                                FirewallProfiles.Domain | FirewallProfiles.Private | FirewallProfiles.Public)
                            {
                                ApplicationName = executablePath,
                                Protocol = FirewallProtocol.UDP,
                                Description = $"ValveServerPicker: Block {regionServers.Count} servers in {region} region for {gameConfig.Name}"
                            };

                            // Set consolidated IP addresses for this region
                            rule.RemoteAddresses = consolidatedIPs.Select(ip => new SingleIP(IPAddress.Parse(ip))).ToArray();

                            // Set unique ports for this region
                            rule.RemotePorts = uniquePorts.ToArray();

                            FirewallManager.Instance.Rules.Add(rule);

                            Debug.WriteLine($"✅ Successfully created regional firewall rule: {ruleName}");
                            Debug.WriteLine($"   Region: {region}");
                            Debug.WriteLine($"   Executable: {executableName}");
                            Debug.WriteLine($"   Servers: {regionServers.Count}");
                            Debug.WriteLine($"   IPs: {consolidatedIPs.Count}");
                            Debug.WriteLine($"   Ports: {uniquePorts.Count}");
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"❌ Error creating regional firewall rule for {executablePath} in {region}: {ex.Message}");
                            allRulesCreated = false;
                        }
                    }

                    // Store currently blocked endpoints for this region
                    var blockedEndpoints = regionServers.SelectMany(s => s.GetServerEndpoints()).ToList();
                    if (!_currentlyBlockedEndpointsByRegion.ContainsKey(gameIndex))
                    {
                        _currentlyBlockedEndpointsByRegion[gameIndex] = new Dictionary<string, List<ServerEndpoint>>();
                    }
                    _currentlyBlockedEndpointsByRegion[gameIndex][region] = blockedEndpoints;
                }

                // Update current regional states
                _currentRegionalFirewallState[gameIndex] = newRegionalStates;

                var totalBlockedServers = newRegionalStates.Values.Sum(s => s.ServerCount);
                Debug.WriteLine($"🎉 Regional firewall rules creation complete:");
                Debug.WriteLine($"   Game: {gameConfig.Name}");
                Debug.WriteLine($"   Regions updated: {regionsToUpdate.Count}");
                Debug.WriteLine($"   Regions removed: {regionsToRemove.Count}");
                Debug.WriteLine($"   Total blocked servers: {totalBlockedServers}");

                return allRulesCreated;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error creating regional firewall rules: {ex.Message}");
                Debug.WriteLine($"Stack trace: {ex.StackTrace}");
                return false;
            }
        }

        /// <summary>
        /// Consolidates IPs and ports for a specific region, handling IP sharing conflicts properly
        /// </summary>
        private (List<ushort> uniquePorts, List<string> consolidatedIPs) ConsolidateIPsAndPortsForRegion(
            List<ServerItem> regionServersToBlock, List<ServerItem> allServers)
        {
            var allPorts = new HashSet<ushort>();
            var ipsToBlock = new HashSet<string>();

            // Get all IPs from selected servers (these should NOT be blocked)
            var selectedServers = allServers.Where(s => s.IsSelected).ToList();
            var selectedIPs = new HashSet<string>();

            foreach (var server in selectedServers)
            {
                foreach (var relay in server.Relays.Where(r => !string.IsNullOrWhiteSpace(r.IPv4)))
                {
                    selectedIPs.Add(relay.IPv4);
                }
            }

            Debug.WriteLine($"🔍 Analyzing IPs for region blocking:");
            Debug.WriteLine($"   Selected IPs globally: {selectedIPs.Count}");
            Debug.WriteLine($"   Regional servers to block: {regionServersToBlock.Count}");

            var conflictedServers = new List<string>();
            var blockedServers = new List<string>();

            foreach (var server in regionServersToBlock)
            {
                Debug.WriteLine($"  Processing regional server: {server.Name} ({server.Location})");

                var serverHasValidIPs = false;

                foreach (var relay in server.Relays.Where(r => !string.IsNullOrWhiteSpace(r.IPv4)))
                {
                    // Generate port range for this relay
                    var startPort = relay.StartPort;
                    var endPort = relay.EndPort;

                    Debug.WriteLine($"    Checking IP: {relay.IPv4}, Ports: {startPort}-{endPort}");

                    // Add all ports in range to the set
                    for (int port = startPort; port <= endPort; port++)
                    {
                        allPorts.Add((ushort)port);
                    }

                    // Check if this IP is shared with selected servers
                    if (selectedIPs.Contains(relay.IPv4))
                    {
                        Debug.WriteLine($"      ⚠️ IP {relay.IPv4} is shared with selected servers - SKIPPING");
                        continue;
                    }
                    else
                    {
                        Debug.WriteLine($"      ✅ IP {relay.IPv4} is safe to block");
                        ipsToBlock.Add(relay.IPv4);
                        serverHasValidIPs = true;
                    }
                }

                if (serverHasValidIPs)
                {
                    blockedServers.Add(server.Name);
                    Debug.WriteLine($"    ✅ {server.Name} will be blocked in regional rule");
                }
                else
                {
                    conflictedServers.Add(server.Name);
                    Debug.WriteLine($"    ❌ {server.Name} has IP sharing conflicts - cannot be blocked");
                }
            }

            var sortedPorts = allPorts.OrderBy(p => p).ToList();
            var consolidatedIPs = ipsToBlock.OrderBy(ip => ip).ToList();

            Debug.WriteLine($"📊 Regional Blocking Results:");
            Debug.WriteLine($"   Unique ports: {sortedPorts.Count}");
            Debug.WriteLine($"   IPs to block: {consolidatedIPs.Count}");
            Debug.WriteLine($"   Successfully blocked: {blockedServers.Count}");
            Debug.WriteLine($"   Conflicted: {conflictedServers.Count}");

            return (sortedPorts, consolidatedIPs);
        }

        public async Task<List<string>> GetCurrentlyBlockedIPsAsync(int gameIndex)
        {
            try
            {
                var gameConfig = _gameConfigs[gameIndex];
                Debug.WriteLine($"🔍 Checking for existing regional firewall rules for {gameConfig.Name}...");

                var allBlockedIPs = new List<string>();

                // Fixed: Look for rules that start with the correct pattern and contain parentheses
                var rulePattern = $"ValveServerPicker - {gameConfig.Name}";
                var regionalRules = FirewallManager.Instance.Rules
                    .Where(r => r.Name.StartsWith(rulePattern) &&
                               r.Name.Contains("(") && r.Name.Contains(")"))
                    .ToList();

                Debug.WriteLine($"Found {regionalRules.Count} regional firewall rules");

                foreach (var rule in regionalRules)
                {
                    Debug.WriteLine($"✅ Found regional rule: {rule.Name}");

                    if (rule.RemoteAddresses != null)
                    {
                        foreach (var address in rule.RemoteAddresses)
                        {
                            if (address is SingleIP singleIP)
                            {
                                var ip = singleIP.ToString();
                                if (!allBlockedIPs.Contains(ip))
                                {
                                    allBlockedIPs.Add(ip);
                                }
                            }
                        }
                    }
                }

                Debug.WriteLine($"📋 Total unique blocked IPs across all regions: {allBlockedIPs.Count}");

                return allBlockedIPs;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error checking existing regional firewall rules: {ex.Message}");
                return new List<string>();
            }
        }

        public async Task<List<ServerItem>> GetCurrentlyBlockedServersAsync(List<ServerItem> allServers, int gameIndex)
        {
            var blockedIPs = await GetCurrentlyBlockedIPsAsync(gameIndex);

            if (!blockedIPs.Any())
            {
                Debug.WriteLine("No blocked IPs found - no servers are blocked");
                return new List<ServerItem>();
            }

            var blockedIPsSet = blockedIPs.ToHashSet();
            var blockedServers = new List<ServerItem>();

            Debug.WriteLine("🔍 Analyzing which servers are blocked by regional rules:");

            foreach (var server in allServers)
            {
                var serverIPs = server.RelayIPs;
                var matchingIPs = serverIPs.Where(ip => blockedIPsSet.Contains(ip)).ToList();

                if (matchingIPs.Any())
                {
                    blockedServers.Add(server);
                    Debug.WriteLine($"  ❌ {server.Name} ({server.Location}) - Region: {server.Region} - Blocked");
                }
                else
                {
                    Debug.WriteLine($"  ✅ {server.Name} ({server.Location}) - Region: {server.Region} - Not blocked");
                }
            }

            Debug.WriteLine($"📊 Result: {blockedServers.Count} servers identified as blocked by regional rules");
            return blockedServers;
        }

        public async Task<bool> RemoveBlockingRulesAsync(int gameIndex)
        {
            if (!IsRunningAsAdministrator())
            {
                Debug.WriteLine("Administrator privileges required to remove firewall rules");
                return false;
            }

            try
            {
                var gameConfig = _gameConfigs[gameIndex];
                Debug.WriteLine($"🗑️ Removing all regional firewall rules for {gameConfig.Name}...");

                // Fixed: Use correct pattern matching for rule removal
                var rulePattern = $"ValveServerPicker - {gameConfig.Name}";
                var regionalRules = FirewallManager.Instance.Rules
                    .Where(r => r.Name.StartsWith(rulePattern) &&
                               r.Name.Contains("(") && r.Name.Contains(")"))
                    .ToList();

                foreach (var rule in regionalRules)
                {
                    FirewallManager.Instance.Rules.Remove(rule);
                    Debug.WriteLine($"  ✅ Removed regional firewall rule: {rule.Name}");
                }

                // Clear tracking data
                _currentlyBlockedEndpointsByRegion.Remove(gameIndex);
                _currentRegionalFirewallState.Remove(gameIndex);

                Debug.WriteLine($"🎉 Successfully removed {regionalRules.Count} regional firewall rules for {gameConfig.Name}");
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"❌ Error removing regional firewall rules: {ex.Message}");
                return false;
            }
        }

        private async Task<bool> RemoveRegionalBlockingRulesAsync(int gameIndex, string region)
        {
            try
            {
                var gameConfig = _gameConfigs[gameIndex];
                Debug.WriteLine($"🗑️ Removing firewall rules for region {region} in {gameConfig.Name}...");

                // Fixed: Use correct pattern matching that includes both primary and Exec rules
                var basePattern = $"ValveServerPicker - {gameConfig.Name}";
                var execPattern = $"ValveServerPicker - {gameConfig.Name} Exec";

                var regionalRules = FirewallManager.Instance.Rules
                    .Where(r => (r.Name.StartsWith(execPattern) || r.Name.StartsWith(basePattern)) &&
                               r.Name.Contains($"- {region} (") &&
                               r.Name.Contains(")"))
                    .ToList();

                foreach (var rule in regionalRules)
                {
                    FirewallManager.Instance.Rules.Remove(rule);
                    Debug.WriteLine($"  ✅ Removed regional rule: {rule.Name}");
                }

                // Clean up tracking data for this region
                if (_currentlyBlockedEndpointsByRegion.ContainsKey(gameIndex))
                {
                    _currentlyBlockedEndpointsByRegion[gameIndex].Remove(region);
                }

                if (_currentRegionalFirewallState.ContainsKey(gameIndex))
                {
                    _currentRegionalFirewallState[gameIndex].Remove(region);
                }

                Debug.WriteLine($"🎉 Removed {regionalRules.Count} rules for region {region}");
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"❌ Error removing regional firewall rules for {region}: {ex.Message}");
                return false;
            }
        }

        public async Task<bool> RemoveAllBlockingRulesAsync()
        {
            if (!IsRunningAsAdministrator())
            {
                Debug.WriteLine("Administrator privileges required to remove firewall rules");
                return false;
            }

            try
            {
                Debug.WriteLine("🗑️ Removing ALL ValveServerPicker firewall rules...");

                var rulesToRemove = FirewallManager.Instance.Rules
                    .Where(r => r.Name.StartsWith("ValveServerPicker"))
                    .ToList();

                foreach (var rule in rulesToRemove)
                {
                    FirewallManager.Instance.Rules.Remove(rule);
                    Debug.WriteLine($"  ✅ Removed firewall rule: {rule.Name}");
                }

                _currentlyBlockedEndpointsByRegion.Clear();
                _currentRegionalFirewallState.Clear();

                Debug.WriteLine($"🎉 Successfully removed {rulesToRemove.Count} ValveServerPicker firewall rules");
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"❌ Error removing all firewall rules: {ex.Message}");
                return false;
            }
        }

        public List<ServerEndpoint> GetCurrentlyBlockedEndpoints(int gameIndex)
        {
            var allEndpoints = new List<ServerEndpoint>();

            if (_currentlyBlockedEndpointsByRegion.ContainsKey(gameIndex))
            {
                foreach (var regionEndpoints in _currentlyBlockedEndpointsByRegion[gameIndex].Values)
                {
                    allEndpoints.AddRange(regionEndpoints);
                }
            }

            return allEndpoints;
        }

        private class GameConfig
        {
            public string Name { get; set; }
            public string FolderName { get; set; }
            public string FolderAlternative { get; set; }
            public string ExecutableName { get; set; }
            public string ExecutableName2 { get; set; }
        }

        private class RegionalFirewallState
        {
            public HashSet<string> ServersToBlock { get; set; } = new();
            public int ServerCount { get; set; }

            public bool Equals(RegionalFirewallState other)
            {
                if (other == null) return false;

                return ServerCount == other.ServerCount &&
                       ServersToBlock.SetEquals(other.ServersToBlock);
            }

            public override bool Equals(object obj)
            {
                return obj is RegionalFirewallState other && Equals(other);
            }

            public override int GetHashCode()
            {
                var hash1 = ServersToBlock.Aggregate(0, (acc, s) => acc ^ s.GetHashCode());
                return hash1 ^ ServerCount.GetHashCode();
            }
        }
    }
}