using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using ConstructionMaterialManager.ViewModels;

namespace ConstructionMaterialManager.Windows
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _viewModel;
        private readonly DispatcherTimer _idleTimer;

        public MainWindow(MainViewModel viewModel)
        {
            _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            DataContext = _viewModel;

            InitializeComponent();

            _viewModel.CloseRequested += ViewModel_CloseRequested;

            InputManager.Current.PreProcessInput += OnPreProcessInput;
            _idleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            _idleTimer.Tick += IdleTimer_Tick;
            _idleTimer.Start();

            Closed += MainWindow_Closed;
        }

        private void OnPreProcessInput(object sender, PreProcessInputEventArgs e)
        {
            _viewModel.RecordUserActivity();
        }

        private void IdleTimer_Tick(object? sender, EventArgs e)
        {
            if (!IsVisible)
                return;

            _idleTimer.Stop();
            try
            {
                _viewModel.HandleIdleTimeout();
            }
            finally
            {
                if (IsVisible)
                    _idleTimer.Start();
            }
        }

        private void ViewModel_CloseRequested(object? sender, EventArgs e)
        {
            Close();
        }

        private void Window_Closing(object? sender, CancelEventArgs e)
        {
            if (!_viewModel.HandleWindowClosing())
            {
                e.Cancel = true;
            }
        }

        private void MainWindow_Closed(object? sender, EventArgs e)
        {
            _idleTimer.Stop();
            _idleTimer.Tick -= IdleTimer_Tick;
            InputManager.Current.PreProcessInput -= OnPreProcessInput;
            _viewModel.CloseRequested -= ViewModel_CloseRequested;
            _viewModel.Dispose();
        }
    }
}
