using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ValveServerPicker.Services
{
    public interface IDispatcherService
    {
        void InvokeOnUIThread(Action action);
        Task InvokeOnUIThreadAsync(Action action);
    }
}
