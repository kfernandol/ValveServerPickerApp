using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;

namespace ValveServerPicker.ViewModels
{
    public abstract partial class BaseWindowViewModel : ObservableObject
    {
        [ObservableProperty]
        private Window? _currentWindow;

        [RelayCommand]
        private void CloseWindow()
        {
            if (CurrentWindow != null)
            {
                CurrentWindow.Close();
            }
            else
            {
                Application.Current.Shutdown();
            }
        }

        [RelayCommand]
        private void MinimizeWindow()
        {
            if (CurrentWindow != null)
            {
                CurrentWindow.WindowState = WindowState.Minimized;
            }
        }

        [RelayCommand]
        private void MaximizeWindow()
        {
            if (CurrentWindow != null)
            {
                CurrentWindow.WindowState = CurrentWindow.WindowState == WindowState.Normal
                    ? WindowState.Maximized
                    : WindowState.Normal;
            }
        }

        // Method to set the window reference when the view is loaded
        public virtual void SetWindow(Window window)
        {
            CurrentWindow = window;
        }
    }
}
