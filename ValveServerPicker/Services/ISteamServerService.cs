using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ValveServerPicker.Models;

namespace ValveServerPicker.Services
{
    public interface ISteamServerService
    {
        Task<List<ServerItem>> GetServersAsync(int appId);
    }
}
