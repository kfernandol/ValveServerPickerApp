using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using ValveServerPicker.ViewModels;
using Microsoft.Xaml.Behaviors;

namespace ValveServerPicker.Behaviors
{
    public class WindowDragBehavior : Behavior<FrameworkElement>
    {
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int wMsg, int wParam, int lParam);

        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int HT_CAPTION = 0x0002;

        protected override void OnAttached()
        {
            base.OnAttached();
            AssociatedObject.MouseLeftButtonDown += OnMouseLeftButtonDown;
            AssociatedObject.MouseEnter += OnMouseEnter;
        }

        protected override void OnDetaching()
        {
            base.OnDetaching();
            AssociatedObject.MouseLeftButtonDown -= OnMouseLeftButtonDown;
            AssociatedObject.MouseEnter -= OnMouseEnter;
        }

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var window = Window.GetWindow(AssociatedObject);
            if (window != null)
            {
                var helper = new WindowInteropHelper(window);
                SendMessage(helper.Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0);
            }
        }

        private void OnMouseEnter(object sender, MouseEventArgs e)
        {
            var window = Window.GetWindow(AssociatedObject);
            if (window != null)
            {
                window.MaxHeight = SystemParameters.MaximizedPrimaryScreenHeight;

                // Ensure ViewModel has window reference
                if (window.DataContext is BaseWindowViewModel viewModel)
                {
                    viewModel.SetWindow(window);
                }
            }
        }
    }
}
