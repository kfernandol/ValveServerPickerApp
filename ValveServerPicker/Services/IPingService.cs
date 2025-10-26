using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ValveServerPicker.Enums;
using ValveServerPicker.Models;

namespace ValveServerPicker.Services
{
    public interface IPingService
    {
        Task StartPingMonitoring(IEnumerable<ServerItem> servers, CancellationToken cancellationToken);
        void StopPingMonitoring();
        event EventHandler<ServerPingUpdatedEventArgs> ServerPingUpdated;
    }

    public class ServerPingUpdatedEventArgs : EventArgs
    {
        public ServerItem Server { get; set; }
        public int NewPing { get; set; }
        public ServerStatus NewStatus { get; set; }
    }
}
