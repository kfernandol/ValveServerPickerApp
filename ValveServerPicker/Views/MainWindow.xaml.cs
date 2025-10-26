using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using ValveServerPicker.ViewModels;

namespace ValveServerPicker.Views
{
    /// <summary>
    /// Lógica de interacción para MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _viewModel;
        public MainWindow(MainViewModel viewModel)
        {
            InitializeComponent();
            _viewModel = viewModel;
            DataContext = _viewModel;

            // Set window reference in ViewModel
            Loaded += async (s, e) =>
            {
                _viewModel.SetWindow(this);
                await _viewModel.InitializeAsync();
            };
        }

        // Event handler para cambio de tab
        private async void GameTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Verificar que el evento viene del TabControl correcto y no de elementos anidados
            if (e.Source is TabControl tabControl &&
                tabControl.Name == "GameTabControl" &&
                _viewModel != null)
            {
                System.Diagnostics.Debug.WriteLine($"Tab changed to index: {tabControl.SelectedIndex}");

                // Ejecutar el comando de cambio de juego
                try
                {
                    await _viewModel.ChangeGameCommand.ExecuteAsync(tabControl.SelectedIndex);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Error executing ChangeGameCommand: {ex.Message}");
                }
            }
        }

        #region Events Window
        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int wMsg, int wParam, int lParam);

        private void pnlControl_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            WindowInteropHelper helper = new WindowInteropHelper(this);
            SendMessage(helper.Handle, 161, 2, 0);
        }

        private void pnlControl_MouseEnter(object sender, MouseEventArgs e)
        {
            this.MaxHeight = SystemParameters.MaximizedPrimaryScreenHeight;
        }

        private void btnClose_Click(object sender, RoutedEventArgs e)
        {
            _viewModel?.Dispose();
            Application.Current.Shutdown();
        }

        private void btnMinimize_Click(object sender, RoutedEventArgs e)
        {
            this.WindowState = WindowState.Minimized;
        }

        private void btnMaximize_Click(object sender, RoutedEventArgs e)
        {
            if (this.WindowState == WindowState.Normal)
                this.WindowState = WindowState.Maximized;
            else
                this.WindowState = WindowState.Normal;
        }

        #endregion
    }
}
