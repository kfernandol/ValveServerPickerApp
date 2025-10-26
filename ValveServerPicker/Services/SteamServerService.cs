using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using ValveServerPicker.Enums;
using ValveServerPicker.Models;

namespace ValveServerPicker.Services
{
    public class SteamServerService : ISteamServerService
    {
        private readonly HttpClient _httpClient;

        public SteamServerService(HttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public async Task<List<ServerItem>> GetServersAsync(int appId)
        {
            try
            {
                var url = $"https://api.steampowered.com/ISteamApps/GetSDRConfig/v1?appid={appId}";

                System.Diagnostics.Debug.WriteLine($"Fetching servers for AppID: {appId}");
                System.Diagnostics.Debug.WriteLine($"URL: {url}");

                var response = await _httpClient.GetStringAsync(url);

                // Log first 500 characters of response for debugging
                System.Diagnostics.Debug.WriteLine($"API Response (first 500 chars): {response.Substring(0, Math.Min(500, response.Length))}");

                // Configure JsonSerializer options for better compatibility
                var options = new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    NumberHandling = JsonNumberHandling.AllowReadingFromString,
                    WriteIndented = true // For better debugging
                };

                var steamData = JsonSerializer.Deserialize<SteamSDRResponse>(response, options);

                if (steamData == null)
                {
                    System.Diagnostics.Debug.WriteLine("Failed to deserialize SteamSDRResponse");
                    return new List<ServerItem>();
                }

                System.Diagnostics.Debug.WriteLine($"Revision: {steamData.Revision}");
                System.Diagnostics.Debug.WriteLine($"Number of POPs found: {steamData.Pops?.Count ?? 0}");

                var servers = new List<ServerItem>();

                if (steamData.Pops != null)
                {
                    foreach (var pop in steamData.Pops)
                    {
                        var location = pop.Value;

                        System.Diagnostics.Debug.WriteLine($"Processing POP: {pop.Key} - {location.Desc}");

                        // Validate that we have geographic coordinates and one or more relays
                        if (location.Relays.Count > 0)
                        {
                            double longitude = 0.0;
                            double latitude = 0.0;
                            string continent = "Unknown";

                            // Extract coordinates if available
                            if (location.Geo != null && location.Geo.Count >= 2)
                            {
                                longitude = location.Geo[0];
                                latitude = location.Geo[1];
                                continent = GetContinentFromCoordinates(longitude, latitude);
                            }

                            var relayIPs = location.Relays?.Select(r => r.IPv4)
                                                          .Where(ip => !string.IsNullOrWhiteSpace(ip))
                                                          .ToList() ?? new List<string>();

                            // Parse city and country from description
                            var (city, country) = ParseCityAndCountry(location.Desc);

                            System.Diagnostics.Debug.WriteLine($"  Coordinates: {longitude}, {latitude}");
                            System.Diagnostics.Debug.WriteLine($"  Continent: {continent}");
                            System.Diagnostics.Debug.WriteLine($"  City: {city}, Country: {country}");
                            System.Diagnostics.Debug.WriteLine($"  Relay IPs: {string.Join(", ", relayIPs)}");

                            var server = new ServerItem
                            {
                                Name = city,                    // City/State name (main display)
                                Location = country,             // Country name (secondary display)
                                Region = continent,
                                Ping = 0,                      // Initialize with 0 (shows "...")
                                Status = ServerStatus.Online,   // Default status
                                IsSelected = false,
                                ServerCode = pop.Key,
                                Longitude = longitude,
                                Latitude = latitude,
                                Relays = location.Relays ?? new List<Relay>() // Store full relay information with ports
                            };

                            System.Diagnostics.Debug.WriteLine($"  Server: {city} ({country})");
                            System.Diagnostics.Debug.WriteLine($"  Relays: {server.Relays.Count}");
                            foreach (var relay in server.Relays.Take(3)) // Log first 3 relays
                            {
                                System.Diagnostics.Debug.WriteLine($"    {relay.IPv4}:{relay.StartPort}-{relay.EndPort}");
                            }

                            servers.Add(server);
                        }
                        else
                        {
                            System.Diagnostics.Debug.WriteLine($"  Skipping {pop.Key}: Invalid or missing geo coordinates");
                        }
                    }
                }

                System.Diagnostics.Debug.WriteLine($"Total servers processed: {servers.Count}");

                // Sort by continent and then by name
                var sortedServers = servers.OrderBy(s => s.Name).ThenBy(s => s.Location).ToList();

                // Log continent distribution
                var continentGroups = sortedServers.GroupBy(s => s.Region);
                foreach (var group in continentGroups)
                {
                    System.Diagnostics.Debug.WriteLine($"Continent {group.Key}: {group.Count()} servers");
                }

                return sortedServers;
            }
            catch (JsonException ex)
            {
                System.Diagnostics.Debug.WriteLine($"JSON parsing error: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"Stack trace: {ex.StackTrace}");
                return new List<ServerItem>();
            }
            catch (HttpRequestException ex)
            {
                System.Diagnostics.Debug.WriteLine($"HTTP request error: {ex.Message}");
                return new List<ServerItem>();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"General error: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"Stack trace: {ex.StackTrace}");
                return new List<ServerItem>();
            }
        }

        /// <summary>
        /// Parses a server description to extract city/state and country
        /// Examples: "Lima (Peru)" -> ("Lima", "Peru")
        ///          "Alibaba Cloud Beijing (China)" -> ("Alibaba Cloud Beijing", "China")
        ///          "New York" -> ("New York", "")
        /// </summary>
        private (string city, string country) ParseCityAndCountry(string description)
        {
            if (string.IsNullOrWhiteSpace(description))
                return ("Unknown", "Unknown");

            // Look for pattern: "Text (Country)"
            var lastOpenParen = description.LastIndexOf('(');
            var lastCloseParen = description.LastIndexOf(')');

            if (lastOpenParen > 0 && lastCloseParen > lastOpenParen)
            {
                // Extract country from parentheses
                var country = description.Substring(lastOpenParen + 1, lastCloseParen - lastOpenParen - 1).Trim();

                // Extract city/state (everything before the parentheses)
                var city = description.Substring(0, lastOpenParen).Trim();

                // Clean up any trailing commas or spaces
                city = city.TrimEnd(',', ' ');

                return (city, country);
            }

            // No parentheses found, treat the whole thing as city
            return (description.Trim(), "");
        }

        private string GetContinentFromCoordinates(double longitude, double latitude)
        {
            System.Diagnostics.Debug.WriteLine($"Determining continent for coordinates: {longitude}, {latitude}");

            // North America: roughly -180 to -50 longitude, 15 to 85 latitude
            if (longitude >= -180 && longitude <= -50 && latitude >= 15 && latitude <= 85)
            {
                System.Diagnostics.Debug.WriteLine("  -> North America");
                return "North America";
            }

            // South America: roughly -90 to -30 longitude, -60 to 15 latitude
            if (longitude >= -90 && longitude <= -30 && latitude >= -60 && latitude <= 15)
            {
                System.Diagnostics.Debug.WriteLine("  -> South America");
                return "South America";
            }

            // Europe: roughly -15 to 60 longitude, 35 to 75 latitude
            if (longitude >= -15 && longitude <= 60 && latitude >= 35 && latitude <= 75)
            {
                System.Diagnostics.Debug.WriteLine("  -> Europe");
                return "Europe";
            }

            // Africa: roughly -20 to 55 longitude, -35 to 40 latitude
            if (longitude >= -20 && longitude <= 55 && latitude >= -35 && latitude <= 40)
            {
                System.Diagnostics.Debug.WriteLine("  -> Africa");
                return "Africa";
            }

            // Asia: roughly 25 to 180 longitude, -10 to 80 latitude
            if (longitude >= 25 && longitude <= 180 && latitude >= -10 && latitude <= 80)
            {
                System.Diagnostics.Debug.WriteLine("  -> Asia");
                return "Asia";
            }

            // Oceania: roughly 110 to 180 longitude, -50 to -10 latitude
            if (longitude >= 110 && longitude <= 180 && latitude >= -50 && latitude <= -10)
            {
                System.Diagnostics.Debug.WriteLine("  -> Oceania");
                return "Oceania";
            }

            // Additional checks for edge cases
            // Russia (Asian part)
            if (longitude >= 60 && longitude <= 180 && latitude >= 50 && latitude <= 80)
            {
                System.Diagnostics.Debug.WriteLine("  -> Asia (Russia)");
                return "Asia";
            }

            System.Diagnostics.Debug.WriteLine("  -> Other");
            return "Other";
        }
    }
}