using CommunityToolkit.Mvvm.ComponentModel;
using System;

namespace RSSReader.Models
{
    public partial class Article : ObservableObject
    {
        public int Id { get; set; }
        public int FeedId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Link { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public DateTime PubDate { get; set; }
        
        [ObservableProperty]
        private bool _isRead;
        
        public string? FeedTitle { get; set; }
    }
}
