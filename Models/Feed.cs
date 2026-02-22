using CommunityToolkit.Mvvm.ComponentModel;
using System;

namespace RSSReader.Models
{
    public partial class Feed : ObservableObject
    {
        public int Id { get; set; }
        
        [ObservableProperty]
        private string _title = string.Empty;
        
        public string Url { get; set; } = string.Empty;
        
        [ObservableProperty]
        private DateTime? _lastRefresh;

        [ObservableProperty]
        private int _unreadCount;

        [ObservableProperty]
        private int _displayOrder;
    }
}
