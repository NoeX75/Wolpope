using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Wolpope.ViewModels;

namespace Wolpope.Views
{
    public partial class WallhavenBrowserView : UserControl
    {
        private MainViewModel? _subscribedVm;
        private bool _pageEditedSinceFocus;

        public WallhavenBrowserView()
        {
            InitializeComponent();
            DataContextChanged += OnDataContextChanged;
            Loaded += (_, _) => AttachVm();
        }

        private MainViewModel? GetVm()
            => (DataContext as MainViewModel) ?? (Application.Current?.MainWindow?.DataContext as MainViewModel);

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            AttachVm();
        }

        private void AttachVm()
        {
            var vm = GetVm();
            if (ReferenceEquals(_subscribedVm, vm)) return;

            if (_subscribedVm != null)
            {
                _subscribedVm.BrowserPageLoaded -= OnBrowserPageLoaded;
            }
            _subscribedVm = vm;
            if (_subscribedVm != null)
            {
                _subscribedVm.BrowserPageLoaded += OnBrowserPageLoaded;
            }
        }

        private void OnBrowserPageLoaded(object? sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                BrowserResultsScrollViewer?.ScrollToTop();
            }), DispatcherPriority.Loaded);
        }

        private void OnSearchBoxKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                GetVm()?.SearchWallhavenBrowserCommand.Execute(null);
                e.Handled = true;
            }
        }

        private void OnPageInputGotFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            _pageEditedSinceFocus = false;
            if (sender is TextBox tb)
            {
                tb.SelectAll();
            }
        }

        private void OnPageInputTextChanged(object sender, TextChangedEventArgs e)
        {
            if (sender is TextBox tb && tb.IsKeyboardFocusWithin)
            {
                _pageEditedSinceFocus = true;
            }
        }

        private void OnPageInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                _pageEditedSinceFocus = false;
                GetVm()?.JumpToBrowserPageInput();
                Keyboard.ClearFocus();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                _pageEditedSinceFocus = false;
                GetVm()?.ResetBrowserPageInput();
                Keyboard.ClearFocus();
                e.Handled = true;
            }
        }

        private void OnPageInputLostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (_pageEditedSinceFocus)
            {
                _pageEditedSinceFocus = false;
                GetVm()?.JumpToBrowserPageInput();
            }
        }

        private static bool IsInsideButton(DependencyObject? source)
        {
            while (source != null)
            {
                if (source is Button) return true;
                source = VisualTreeHelper.GetParent(source);
            }
            return false;
        }

        private void OnResultCardMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            if (IsInsideButton(e.OriginalSource as DependencyObject)) return;

            if (sender is FrameworkElement fe && fe.DataContext is WallhavenBrowseCardItem card)
            {
                GetVm()?.PreviewBrowserItemCommand.Execute(card);
                e.Handled = true;
            }
        }
    }
}
