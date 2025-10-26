using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media;
using ValveServerPicker.Enums;

namespace ValveServerPicker.Models
{
    public partial class ServerItem : ObservableObject
    {
        [ObservableProperty]
        private string _name = string.Empty;

        [ObservableProperty]
        private string _location = string.Empty;

        [ObservableProperty]
        private string _region = string.Empty;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(PingColor), nameof(PingDisplay))]
        private int _ping;

        [ObservableProperty]
        private ServerStatus _status;

        [ObservableProperty]
        private bool _isSelected;

        [ObservableProperty]
        private bool _isEnabled = true;

        // Geographic and network info
        public string ServerCode { get; set; } = string.Empty;
        public double Longitude { get; set; }
        public double Latitude { get; set; }

        // Updated to store full relay information with ports
        public List<Relay> Relays { get; set; } = new();

        // Legacy property for backward compatibility
        public List<string> RelayIPs => Relays.Select(r => r.IPv4).Where(ip => !string.IsNullOrWhiteSpace(ip)).ToList();

        // Static event for selection changes (used by firewall management)
        public static event EventHandler<ServerItem> SelectionChanged;

        // Get all unique endpoints (IP + Port combinations) for this server
        public List<ServerEndpoint> GetServerEndpoints()
        {
            var endpoints = new List<ServerEndpoint>();

            foreach (var relay in Relays.Where(r => !string.IsNullOrWhiteSpace(r.IPv4)))
            {
                endpoints.Add(new ServerEndpoint
                {
                    IPv4 = relay.IPv4,
                    StartPort = relay.StartPort,
                    EndPort = relay.EndPort,
                    ServerName = Name,
                    ServerCode = ServerCode
                });
            }

            return endpoints;
        }

        public Brush PingColor
        {
            get
            {
                if (!IsEnabled)
                {
                    return new SolidColorBrush(Color.FromRgb(156, 163, 175)); // gray-400 when disabled
                }

                return Ping switch
                {
                    0 => new SolidColorBrush(Color.FromRgb(107, 114, 128)),     // gray-500 for initial state
                    <= 75 => new SolidColorBrush(Color.FromRgb(22, 163, 74)),   // green-600
                    <= 120 => new SolidColorBrush(Color.FromRgb(202, 138, 4)),  // yellow-600  
                    999 => new SolidColorBrush(Color.FromRgb(107, 114, 128)),   // gray-500 for timeout
                    _ => new SolidColorBrush(Color.FromRgb(220, 38, 38))        // red-600
                };
            }
        }

        public string PingDisplay
        {
            get
            {
                return Ping switch
                {
                    0 => "...",        // No ping yet (initial state or service disabled)
                    999 => "Timeout",  // Failed ping
                    _ => $"{Ping}ms"   // Normal ping result
                };
            }
        }

        // Notify ViewModel about selection changes for firewall updates
        partial void OnIsSelectedChanged(bool value)
        {
            SelectionChanged?.Invoke(this, this);
        }

        // Update PingColor when IsEnabled changes
        partial void OnIsEnabledChanged(bool value)
        {
            OnPropertyChanged(nameof(PingColor));
        }

        // Helper method to get the best relay IP for pinging
        public string GetPrimaryRelayIP()
        {
            return RelayIPs.FirstOrDefault() ?? string.Empty;
        }

        // Helper method to check if server has valid relay IPs
        public bool HasValidRelays()
        {
            return Relays.Any() && Relays.All(r => !string.IsNullOrWhiteSpace(r.IPv4));
        }
    }
}
