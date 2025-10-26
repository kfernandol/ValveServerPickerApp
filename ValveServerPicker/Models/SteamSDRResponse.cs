using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace ValveServerPicker.Models
{
    public class Relay
    {
        [JsonPropertyName("ipv4")]
        public string IPv4 { get; set; } = string.Empty;

        [JsonPropertyName("port_range")]
        public List<int> PortRange { get; set; } = new();

        // Helper properties for easier access
        public int StartPort => PortRange[0];
        public int EndPort => PortRange[1];

        public string PortRangeString => $"{StartPort}-{EndPort}";
    }

    public class Location
    {
        [JsonPropertyName("desc")]
        public string Desc { get; set; } = string.Empty;

        [JsonPropertyName("geo")]
        public List<double> Geo { get; set; } = new();

        [JsonPropertyName("partners")]
        public int Partners { get; set; }

        [JsonPropertyName("tier")]
        public int Tier { get; set; }

        [JsonPropertyName("relays")]
        public List<Relay> Relays { get; set; } = new();
    }

    public class SteamSDRResponse
    {
        [JsonPropertyName("revision")]
        public long Revision { get; set; }

        [JsonPropertyName("pops")]
        public Dictionary<string, Location> Pops { get; set; } = new();
    }
}
