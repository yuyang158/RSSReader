using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.ServiceModel.Syndication;
using System.Threading.Tasks;
using System.Xml;
using RSSReader.Models;

namespace RSSReader.Services
{
    public class RssService
    {
        private readonly HttpClient _httpClient;
        
        // 外部抓取器委托（用于调用 WebView2）
        public Func<string, Task<string>>? ExternalFetcher { get; set; }

        public RssService()
        {
            _httpClient = new HttpClient();
            // 模拟常用浏览器 UA
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0.0.0 Safari/537.36");
        }

        public async Task<List<Article>> FetchFeedArticlesAsync(string feedUrl, int feedId)
        {
            try
            {
                var content = await FetchContentAsync(feedUrl);
                return ParseFeed(content, feedId);
            }
            catch (Exception ex)
            {
                // If HttpClient failed or XML parsing failed (often due to HTML response from Cloudflare),
                // and ExternalFetcher is available, try it as a last resort.
                if (ExternalFetcher != null)
                {
                    try
                    {
                        System.Diagnostics.Debug.WriteLine($"Initial fetch/parse failed for {feedUrl}, trying ExternalFetcher... ({ex.Message})");
                        var content = await ExternalFetcher(feedUrl);
                        if (!string.IsNullOrWhiteSpace(content))
                        {
                            return ParseFeed(content, feedId);
                        }
                    }
                    catch (Exception innerEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"ExternalFetcher also failed: {innerEx.Message}");
                    }
                }
                
                System.Diagnostics.Debug.WriteLine($"Error fetching feed {feedUrl}: {ex.Message}");
                return new List<Article>();
            }
        }
        
        private async Task<string> FetchContentAsync(string url)
        {
            try
            {
                return await _httpClient.GetStringAsync(url);
            }
            catch (HttpRequestException ex)
            {
                // 如果是 403 (Forbidden) 或 503 (Service Unavailable - 常用于 Cloudflare)，尝试使用 WebView2
                if ((ex.StatusCode == System.Net.HttpStatusCode.Forbidden || 
                     ex.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable) && 
                    ExternalFetcher != null)
                {
                    System.Diagnostics.Debug.WriteLine($"HttpClient failed for {url} (Status: {ex.StatusCode}), using ExternalFetcher...");
                    return await ExternalFetcher(url);
                }
                throw;
            }
        }

        private List<Article> ParseFeed(string content, int feedId)
        {
            if (string.IsNullOrWhiteSpace(content)) return new List<Article>();

            // 清理可能存在的 BOM 或空白
            content = content.Trim();
            // 简单防御：如果返回的是 HTML 错误页而非 XML，XmlReader 会抛出异常，被外层捕获
            
            using var stringReader = new StringReader(content);
            using var xmlReader = XmlReader.Create(stringReader);
            var feed = SyndicationFeed.Load(xmlReader);

            if (feed == null) return new List<Article>();

            return feed.Items.Select(item => {
                string contentText = string.Empty;
                if (item.Content is TextSyndicationContent textContent && !string.IsNullOrWhiteSpace(textContent.Text))
                {
                    contentText = textContent.Text;
                }
                else if (item.Summary is TextSyndicationContent summaryContent && !string.IsNullOrWhiteSpace(summaryContent.Text))
                {
                    contentText = summaryContent.Text;
                }
                
                var link = item.Links.FirstOrDefault()?.Uri.ToString() ?? string.Empty;
                var title = item.Title?.Text ?? "No Title";

                if (string.IsNullOrWhiteSpace(contentText) && !string.IsNullOrWhiteSpace(link))
                {
                     contentText = $@"
                        <div style='text-align: center; margin-top: 50px;'>
                            <h3 style='color: #555;'>此文章暂无预览内容</h3>
                            <p><a href='{link}' style='font-size: 16px; padding: 10px 20px; background: #2D72D9; color: white; border-radius: 4px; text-decoration: none; display: inline-block;'>点击此处阅读原文</a></p>
                            <p style='color: #999; font-size: 12px; margin-top: 10px;'>{link}</p>
                        </div>";
                }
                
                return new Article
                {
                    FeedId = feedId,
                    Title = title,
                    Link = link,
                    Content = contentText,
                    PubDate = item.PublishDate.UtcDateTime,
                    IsRead = false,
                    FeedTitle = feed.Title?.Text
                };
            }).ToList();
        }
    }
}
