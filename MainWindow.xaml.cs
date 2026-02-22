using System;
using System.Windows;
using RSSReader.ViewModels;
using WinForms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace RSSReader
{
    public partial class MainWindow : Window
    {
        private WinForms.NotifyIcon _notifyIcon = null!;

        public MainWindow()
        {
            InitializeComponent();
            var vm = new MainViewModel();
            DataContext = vm;
            
            InitializeNotifyIcon();
            RSSReader.Helpers.LanguageManager.LanguageChanged += (s, e) => UpdateTrayTexts();
            UpdateTrayTexts();
            
            // Set up external fetcher for Cloudflare bypass
            vm.SetExternalFetcher(FetchStringViaWebView);
            InitializeFetcherWebView();
        }

        private async void InitializeFetcherWebView()
        {
            await FetcherWebView.EnsureCoreWebView2Async();
            // Set a real UserAgent to pass checks
            FetcherWebView.CoreWebView2.Settings.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0.0.0 Safari/537.36";
        }

        private async System.Threading.Tasks.Task<string> FetchStringViaWebView(string url)
        {
            try
            {
                // Ensure initialized
                if (FetcherWebView.CoreWebView2 == null)
                    await FetcherWebView.EnsureCoreWebView2Async();

                // Navigate
                FetcherWebView.Source = new Uri(url);

                // Poll for success (max 30 seconds)
                for (int i = 0; i < 30; i++)
                {
                    await System.Threading.Tasks.Task.Delay(1000);

                    try
                    {
                        // Check title to see if still challenging
                        var titleJson = await FetcherWebView.ExecuteScriptAsync("document.title");
                        if (titleJson.Contains("Just a moment") || titleJson.Contains("Attention Required"))
                        {
                            continue;
                        }

                        // Try to fetch content via JS fetch (most reliable as it gets raw text)
                        var resultJson = await FetcherWebView.ExecuteScriptAsync("await fetch(window.location.href).then(r => r.text()).catch(e => document.body.innerText)");
                        
                        if (!string.IsNullOrEmpty(resultJson) && resultJson != "null")
                        {
                            try 
                            {
                                var content = System.Text.Json.JsonSerializer.Deserialize<string>(resultJson);
                                if (!string.IsNullOrWhiteSpace(content) && (content.Contains("<rss") || content.Contains("<feed")))
                                {
                                    return content;
                                }
                            }
                            catch 
                            {
                                // Fallback unescape
                            }
                        }
                    }
                    catch { /* Ignore transient errors */ }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"WebView fetch error: {ex.Message}");
            }
            return string.Empty;
        }

        private void InitializeNotifyIcon()
        {
            _notifyIcon = new WinForms.NotifyIcon();
            // 使用系统默认应用程序图标
            _notifyIcon.Icon = Drawing.SystemIcons.Application; 
            _notifyIcon.Visible = false;
            _notifyIcon.DoubleClick += (s, args) => ShowWindow();
        }

        private void UpdateTrayTexts()
        {
            if (_notifyIcon == null) return;

            string appTitle = RSSReader.Helpers.LanguageManager.GetString("AppTitle");
            _notifyIcon.Text = appTitle;

            var contextMenu = new WinForms.ContextMenuStrip();
            contextMenu.Items.Add(RSSReader.Helpers.LanguageManager.GetString("Tray_Show"), null, (s, e) => ShowWindow());
            contextMenu.Items.Add(RSSReader.Helpers.LanguageManager.GetString("Tray_Exit"), null, (s, e) => {
                _notifyIcon.Dispose();
                System.Windows.Application.Current.Shutdown();
            });
            _notifyIcon.ContextMenuStrip = contextMenu;
        }

        protected override void OnStateChanged(EventArgs e)
        {
            if (WindowState == WindowState.Minimized)
            {
                Hide();
                _notifyIcon.Visible = true;
                string title = RSSReader.Helpers.LanguageManager.GetString("AppTitle");
                string msg = RSSReader.Helpers.LanguageManager.GetString("Tray_MinimizedMsg");
                _notifyIcon.ShowBalloonTip(2000, title, msg, WinForms.ToolTipIcon.Info);
            }
            base.OnStateChanged(e);
        }

        private void ShowWindow()
        {
            Show();
            WindowState = WindowState.Normal;
            _notifyIcon.Visible = false;
            Activate();
        }

        private void OnArticleSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (DataContext is MainViewModel vm && sender is System.Windows.Controls.ListBox listBox)
            {
                vm.SelectedArticle = listBox.SelectedItem as Models.Article;
            }
        }
        
        private void Hyperlink_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
                e.Handled = true;
            }
            catch (Exception ex)
            {
                string msgFormat = RSSReader.Helpers.LanguageManager.GetString("Msg_OpenLinkError");
                System.Windows.MessageBox.Show(string.Format(msgFormat, ex.Message));
            }
        }

        private System.Windows.Point _dragStartPoint;
        private RSSReader.Helpers.DragAdorner? _adorner;
        private System.Windows.Documents.AdornerLayer? _layer;

        private void ListView_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            _dragStartPoint = e.GetPosition(null);
        }

        private void ListView_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            System.Windows.Point mousePos = e.GetPosition(null);
            System.Windows.Vector diff = _dragStartPoint - mousePos;

            if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed &&
                (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                 Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance))
            {
                var listView = sender as System.Windows.Controls.ListView;
                var listViewItem = FindAncestor<System.Windows.Controls.ListViewItem>((DependencyObject)e.OriginalSource);

                if (listViewItem == null) return;

                var feed = (RSSReader.Models.Feed)listView.ItemContainerGenerator.ItemFromContainer(listViewItem);
                
                // Init Adorner
                if (listView != null)
                {
                    _layer = System.Windows.Documents.AdornerLayer.GetAdornerLayer(listView);
                    _adorner = new RSSReader.Helpers.DragAdorner(listView, listViewItem);
                    _layer.Add(_adorner);
                }

                try
                {
                    System.Windows.DragDrop.DoDragDrop(listViewItem, feed, System.Windows.DragDropEffects.Move);
                }
                finally
                {
                    if (_layer != null && _adorner != null)
                    {
                        _layer.Remove(_adorner);
                        _adorner = null;
                        _layer = null;
                    }
                }
            }
        }

        private void ListView_GiveFeedback(object sender, System.Windows.GiveFeedbackEventArgs e)
        {
            if (_adorner != null && sender is System.Windows.Controls.ListView listView)
            {
                var screenPos = System.Windows.Forms.Cursor.Position;
                var pos = listView.PointFromScreen(new System.Windows.Point(screenPos.X, screenPos.Y));
                _adorner.UpdatePosition(new System.Windows.Point(pos.X - 20, pos.Y - 10));
            }
        }

        private void ListView_Drop(object sender, System.Windows.DragEventArgs e)
        {
            if (sender is System.Windows.Controls.ListView listView)
            {
                if (e.Data.GetDataPresent(typeof(RSSReader.Models.Feed)))
                {
                    var droppedData = e.Data.GetData(typeof(RSSReader.Models.Feed)) as RSSReader.Models.Feed;
                    var targetItem = FindAncestor<System.Windows.Controls.ListViewItem>((DependencyObject)e.OriginalSource);

                    if (targetItem != null && droppedData != null)
                    {
                        var targetFeed = (RSSReader.Models.Feed)listView.ItemContainerGenerator.ItemFromContainer(targetItem);
                        
                        if (DataContext is MainViewModel vm)
                        {
                            int oldIdx = vm.Feeds.IndexOf(droppedData);
                            int newIdx = vm.Feeds.IndexOf(targetFeed);
                            
                            if (oldIdx != newIdx)
                            {
                                vm.Feeds.Move(oldIdx, newIdx);
                                _ = vm.SaveFeedOrderAsync();
                            }
                        }
                    }
                }
            }
        }

        private static T FindAncestor<T>(DependencyObject current) where T : DependencyObject
        {
            do
            {
                if (current is T)
                {
                    return (T)current;
                }
                current = System.Windows.Media.VisualTreeHelper.GetParent(current);
            }
            while (current != null);
            return null;
        }

        protected override void OnClosed(EventArgs e)
        {
            _notifyIcon.Dispose();
            base.OnClosed(e);
        }
    }
}
