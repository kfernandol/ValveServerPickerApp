using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ValveServerPicker.Models
{
    public class ServerEndpoint
    {
        public string IPv4 { get; set; }
        public int StartPort { get; set; }
        public int EndPort { get; set; }
        public string ServerName { get; set; }
        public string ServerCode { get; set; }

        public string EndpointKey => $"{IPv4}:{StartPort}-{EndPort}";

        public override string ToString() => $"{IPv4}:{StartPort}-{EndPort} ({ServerName})";
    }
}
