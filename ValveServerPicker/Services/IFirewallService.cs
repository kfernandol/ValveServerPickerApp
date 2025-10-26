using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ValveServerPicker.Models;

namespace ValveServerPicker.Services
{
    public interface IFirewallService
    {
        /// <summary>
        /// Creates firewall rules to block all servers except the selected ones
        /// Now includes port-specific blocking and conflict detection
        /// </summary>
        /// <param name="allServers">Complete list of servers for conflict analysis</param>
        /// <param name="gameIndex">Game index (0 = TF2, 1 = CS2)</param>
        /// <returns>True if rules were created successfully</returns>
        Task<bool> CreateBlockingRulesAsync(List<ServerItem> allServers, int gameIndex);

        /// <summary>
        /// Removes all firewall rules created by ValveServerPicker for a specific game
        /// </summary>
        /// <param name="gameIndex">Game index (0 = TF2, 1 = CS2)</param>
        /// <returns>True if rules were removed successfully</returns>
        Task<bool> RemoveBlockingRulesAsync(int gameIndex);

        /// <summary>
        /// Removes all firewall rules created by ValveServerPicker for all games
        /// </summary>
        /// <returns>True if all rules were removed successfully</returns>
        Task<bool> RemoveAllBlockingRulesAsync();

        /// <summary>
        /// Checks if the current user has administrator privileges
        /// </summary>
        /// <returns>True if running as administrator</returns>
        bool IsRunningAsAdministrator();

        /// <summary>
        /// Gets the game executable path for the specified game
        /// </summary>
        /// <param name="gameIndex">Game index (0 = TF2, 1 = CS2)</param>
        /// <returns>Path to the game executable, or null if not found</returns>
        Task<string> FindGameExecutableAsync(int gameIndex);

        /// <summary>
        /// Gets information about currently blocked server endpoints
        /// </summary>
        /// <param name="gameIndex">Game index (0 = TF2, 1 = CS2)</param>
        /// <returns>List of currently blocked endpoints</returns>
        List<ServerEndpoint> GetCurrentlyBlockedEndpoints(int gameIndex);

        /// <summary>
        /// Gets list of IP addresses that are currently blocked by existing firewall rules
        /// </summary>
        /// <param name="gameIndex">Game index (0 = TF2, 1 = CS2)</param>
        /// <returns>List of blocked IP addresses</returns>
        Task<List<string>> GetCurrentlyBlockedIPsAsync(int gameIndex);

        /// <summary>
        /// Determines which servers are currently blocked based on existing firewall rules
        /// </summary>
        /// <param name="allServers">Complete list of servers to check</param>
        /// <param name="gameIndex">Game index (0 = TF2, 1 = CS2)</param>
        /// <returns>List of servers that are currently blocked</returns>
        Task<List<ServerItem>> GetCurrentlyBlockedServersAsync(List<ServerItem> allServers, int gameIndex);
    }
}