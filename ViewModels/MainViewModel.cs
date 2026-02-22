using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RSSReader.Data;
using RSSReader.Models;
using RSSReader.Services;
using RSSReader;

namespace RSSReader.ViewModels
{
    public partial class MainViewModel : ObservableObject
    {
        private readonly DatabaseService _dbService;
        private readonly RssService _rssService;

        [ObservableProperty]
        private ObservableCollection<Feed> _feeds = new();

        [ObservableProperty]
        private ObservableCollection<Article> _articles = new();

        [ObservableProperty]
        private Feed? _selectedFeed;
        
        [ObservableProperty]
        private Article? _selectedArticle;

        [ObservableProperty]
        private bool _isLoading;
        
        [ObservableProperty]
        private string _searchQuery = string.Empty;

        // 0: 手动, 1: 1分钟, 2: 5分钟, 3: 10分钟
        [ObservableProperty]
        private int _refreshIntervalIndex;

        // 0: Chinese, 1: English
        [ObservableProperty]
        private int _languageIndex;

        private System.Windows.Threading.DispatcherTimer _refreshTimer = null!;

        public MainViewModel()
        {
            _dbService = new DatabaseService();
            _rssService = new RssService();
            
            InitializeTimer();
            LoadSettings();

            // Initial load
            LoadFeedsCommand.Execute(null);
            LoadArticlesCommand.Execute(null);
            
            // Auto refresh on startup (fire and forget)
            RefreshAllCommand.Execute(null);
        }

        public void SetExternalFetcher(Func<string, Task<string>> fetcher)
        {
            _rssService.ExternalFetcher = fetcher;
        }

        private void InitializeTimer()
        {
            _refreshTimer = new System.Windows.Threading.DispatcherTimer();
            _refreshTimer.Tick += async (s, e) => await RefreshAll();
        }

        partial void OnRefreshIntervalIndexChanged(int value)
        {
            UpdateTimerInterval();
            _ = _dbService.SaveSettingAsync("RefreshIntervalIndex", value.ToString());
        }

        partial void OnLanguageIndexChanged(int value)
        {
             string langCode = value == 1 ? "en-US" : "zh-CN";
             RSSReader.Helpers.LanguageManager.SetLanguage(langCode);
             _ = _dbService.SaveSettingAsync("LanguageIndex", value.ToString());
        }

        private void UpdateTimerInterval()
        {
            _refreshTimer.Stop();
            switch (RefreshIntervalIndex)
            {
                case 1: // 1 min
                    _refreshTimer.Interval = TimeSpan.FromMinutes(1);
                    _refreshTimer.Start();
                    break;
                case 2: // 5 min
                    _refreshTimer.Interval = TimeSpan.FromMinutes(5);
                    _refreshTimer.Start();
                    break;
                case 3: // 10 min
                    _refreshTimer.Interval = TimeSpan.FromMinutes(10);
                    _refreshTimer.Start();
                    break;
                default:
                    // Manual (Index 0)
                    break;
            }
        }

        private async void LoadSettings()
        {
            var value = await _dbService.GetSettingAsync("RefreshIntervalIndex");
            if (int.TryParse(value, out int index))
            {
                RefreshIntervalIndex = index;
            }

            var langValue = await _dbService.GetSettingAsync("LanguageIndex");
            if (int.TryParse(langValue, out int langIndex))
            {
                LanguageIndex = langIndex;
            }
            else
            {
                LanguageIndex = 0; // Default Chinese
            }
        }

        partial void OnSelectedFeedChanged(Feed? value)
        {
            LoadArticlesCommand.Execute(null);
        }
        
        partial void OnSelectedArticleChanged(Article? value)
        {
            if (value != null && !value.IsRead)
            {
                MarkAsReadCommand.Execute(value);
            }
        }
        
        partial void OnSearchQueryChanged(string value)
        {
            // Debounce or immediate search logic here?
            // For simplicity, trigger search on Enter or button click via Command
        }

        [RelayCommand]
        private async Task DeleteFeed(Feed feed)
        {
            if (feed == null) return;
            
            string msgFormat = RSSReader.Helpers.LanguageManager.GetString("Msg_DeleteConfirm");
            string title = RSSReader.Helpers.LanguageManager.GetString("Msg_ConfirmTitle");
            string message = string.Format(msgFormat, feed.Title);

            var result = System.Windows.MessageBox.Show(message, title, System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning);
            if (result == System.Windows.MessageBoxResult.Yes)
            {
                await _dbService.DeleteFeedAsync(feed.Id);
                Feeds.Remove(feed);
                if (SelectedFeed == feed)
                {
                    SelectedFeed = null;
                }
                // Refresh article list (show all articles or empty depending on design, here show all)
                await LoadArticles();
            }
        }

        [RelayCommand]
        private async Task ShowAddFeedDialog()
        {
            var dialog = new AddFeedWindow();
            // Set Owner to Main Window if possible, but VM doesn't know about View.
            // WPF handles ownership if just ShowDialog is called on active window context usually.
            // Or we can use Application.Current.MainWindow.
            dialog.Owner = System.Windows.Application.Current.MainWindow;
            
            if (dialog.ShowDialog() == true)
            {
                var url = dialog.FeedUrl;
                if (!string.IsNullOrWhiteSpace(url))
                {
                    await AddFeedAsync(url);
                }
            }
        }

        private async Task AddFeedAsync(string url)
        {
            IsLoading = true;
            try
            {
                var existing = await _dbService.GetFeedByUrlAsync(url);
                if (existing != null)
                {
                    return;
                }

                string defaultTitle = RSSReader.Helpers.LanguageManager.GetString("Default_NewFeed");
                var feed = new Feed { Url = url, Title = defaultTitle, LastRefresh = DateTime.Now };
                var id = await _dbService.AddFeedAsync(feed);
                feed.Id = id;
                Feeds.Add(feed);
                
                await RefreshFeed(feed);
            }
            catch (Exception ex)
            {
                string msgFormat = RSSReader.Helpers.LanguageManager.GetString("Msg_AddError");
                string title = RSSReader.Helpers.LanguageManager.GetString("Msg_ErrorTitle");
                string message = string.Format(msgFormat, ex.Message);
                System.Windows.MessageBox.Show(message, title, System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                System.Diagnostics.Debug.WriteLine($"Error adding feed: {ex.Message}");
            }
            finally
            {
                IsLoading = false;
            }
        }

        [RelayCommand]
        private async Task LoadFeeds()
        {
            IsLoading = true;
            var feeds = await _dbService.GetFeedsAsync();
            Feeds.Clear();
            foreach (var feed in feeds)
            {
                Feeds.Add(feed);
            }
            IsLoading = false;
        }

        [RelayCommand]
        private async Task LoadArticles()
        {
            IsLoading = true;
            var articles = await _dbService.GetArticlesAsync(SelectedFeed?.Id, false, SearchQuery);
            Articles.Clear();
            foreach (var article in articles)
            {
                Articles.Add(article);
            }
            // Auto-select first article if none selected (e.g. fresh load or refresh)
            if (Articles.Any() && SelectedArticle == null)
            {
                SelectedArticle = Articles.First();
            }
            IsLoading = false;
        }
        
        [RelayCommand]
        private async Task RefreshAll()
        {
            IsLoading = true;
            foreach (var feed in Feeds)
            {
                await RefreshFeed(feed);
            }
            await LoadArticles(); // Reload list
            IsLoading = false;
        }

        private async Task RefreshFeed(Feed feed)
        {
            try
            {
                var fetchedArticles = await _rssService.FetchFeedArticlesAsync(feed.Url, feed.Id);
                if (fetchedArticles.Any())
                {
                     // Update Feed Title if it's "New Feed" or valid
                     // Ideally RssService returns the Feed object with Title
                     // For now, let's assume the first article's FeedTitle is correct if RssService sets it
                     var newTitle = fetchedArticles.First().FeedTitle;
                     string defaultTitle = RSSReader.Helpers.LanguageManager.GetString("Default_NewFeed");
                     // Check against both current localized default and potentially saved English default just in case, or just current.
                     // A robust way is to check if it equals URL or the default string.
                     if (!string.IsNullOrEmpty(newTitle) && (feed.Title == defaultTitle || feed.Title == "New Feed" || feed.Title == feed.Url))
                     {
                         feed.Title = newTitle; // Update UI (ObservableObject)
                         await _dbService.UpdateFeedTitleAsync(feed.Id, newTitle);
                     }
                     
                     await _dbService.SaveArticlesAsync(fetchedArticles);
                     feed.LastRefresh = DateTime.Now; // Update UI
                     await _dbService.UpdateFeedLastRefreshAsync(feed.Id, DateTime.Now);
                     
                     // Update Unread Count
                     feed.UnreadCount = await _dbService.GetUnreadCountAsync(feed.Id);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to refresh {feed.Url}: {ex.Message}");
            }
        }

        [RelayCommand]
        private async Task MarkAsRead(Article article)
        {
            if (article == null || article.IsRead) return;
            
            article.IsRead = true;
            await _dbService.MarkArticleReadAsync(article.Id, true);
            
            var feed = Feeds.FirstOrDefault(f => f.Id == article.FeedId);
            if (feed != null && feed.UnreadCount > 0)
            {
                feed.UnreadCount--;
            }
        }

        [RelayCommand]
        private async Task MarkFeedRead(Feed feed)
        {
            if (feed == null) return;
            await _dbService.MarkAllReadAsync(feed.Id);
            feed.UnreadCount = 0;
            
            // If viewing this feed (or All), update articles in list
            if (SelectedFeed == feed || SelectedFeed == null)
            {
                foreach (var art in Articles) 
                {
                    if (art.FeedId == feed.Id) art.IsRead = true;
                }
            }
        }

        public async Task SaveFeedOrderAsync()
        {
            for(int i=0; i<Feeds.Count; i++)
            {
                Feeds[i].DisplayOrder = i;
            }
            await _dbService.UpdateFeedOrderAsync(Feeds);
        }

        [RelayCommand]
        private async Task Search()
        {
            await LoadArticles();
        }
    }
}
