using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Data.Sqlite;
using RSSReader.Models;

namespace RSSReader.Data
{
    public class DatabaseService
    {
        private readonly string _dbPath;
        private string ConnectionString => $"Data Source={_dbPath}";

        public DatabaseService()
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var appFolder = Path.Combine(appData, "RSSReader");
            if (!Directory.Exists(appFolder))
            {
                Directory.CreateDirectory(appFolder);
            }
            _dbPath = Path.Combine(appFolder, "rssdata.db");
            
            InitializeDatabase();
        }

        private void InitializeDatabase()
        {
            using var conn = GetConnection();
            conn.Open();

            // Create Feeds table
            conn.Execute(@"
                CREATE TABLE IF NOT EXISTS Feeds (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Title TEXT,
                    Url TEXT UNIQUE,
                    LastRefresh TEXT,
                    DisplayOrder INTEGER DEFAULT 0
                )");

            // Try add DisplayOrder if missing (migration)
            try { conn.Execute("ALTER TABLE Feeds ADD COLUMN DisplayOrder INTEGER DEFAULT 0"); } catch {}

            // Create Articles table
            conn.Execute(@"
                CREATE TABLE IF NOT EXISTS Articles (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    FeedId INTEGER,
                    Title TEXT,
                    Link TEXT UNIQUE,
                    Content TEXT,
                    PubDate TEXT,
                    IsRead INTEGER DEFAULT 0,
                    FOREIGN KEY(FeedId) REFERENCES Feeds(Id)
                )");
                
            conn.Execute(@"
                CREATE TABLE IF NOT EXISTS Settings (
                    Key TEXT PRIMARY KEY,
                    Value TEXT
                )");

            // Ensure index for performance
            conn.Execute("CREATE INDEX IF NOT EXISTS IDX_Articles_FeedId ON Articles(FeedId)");
            conn.Execute("CREATE INDEX IF NOT EXISTS IDX_Articles_PubDate ON Articles(PubDate)");
        }

        private SqliteConnection GetConnection()
        {
            return new SqliteConnection(ConnectionString);
        }
        
        // --- Settings Operations ---

        public async Task<string?> GetSettingAsync(string key)
        {
            using var conn = GetConnection();
            return await conn.QuerySingleOrDefaultAsync<string>("SELECT Value FROM Settings WHERE Key = @Key", new { Key = key });
        }

        public async Task SaveSettingAsync(string key, string value)
        {
            using var conn = GetConnection();
            var sql = @"
                INSERT INTO Settings (Key, Value) VALUES (@Key, @Value)
                ON CONFLICT(Key) DO UPDATE SET Value = @Value";
            await conn.ExecuteAsync(sql, new { Key = key, Value = value });
        }

        // --- Feed Operations ---

        public async Task<int> AddFeedAsync(Feed feed)
        {
            using var conn = GetConnection();
            var maxOrder = await conn.ExecuteScalarAsync<int?>("SELECT MAX(DisplayOrder) FROM Feeds") ?? 0;
            feed.DisplayOrder = maxOrder + 1;
            
            var sql = @"
                INSERT INTO Feeds (Title, Url, LastRefresh, DisplayOrder)
                VALUES (@Title, @Url, @LastRefresh, @DisplayOrder);
                SELECT last_insert_rowid();";
            return await conn.QuerySingleAsync<int>(sql, feed);
        }

        public async Task<IEnumerable<Feed>> GetFeedsAsync()
        {
            using var conn = GetConnection();
            var sql = @"
                SELECT 
                    f.*, 
                    (SELECT COUNT(1) FROM Articles a WHERE a.FeedId = f.Id AND a.IsRead = 0) AS UnreadCount
                FROM Feeds f
                ORDER BY f.DisplayOrder, f.Id";
            return await conn.QueryAsync<Feed>(sql);
        }

        public async Task UpdateFeedOrderAsync(IEnumerable<Feed> feeds)
        {
            using var conn = GetConnection();
            conn.Open();
            using var transaction = conn.BeginTransaction();
            foreach (var feed in feeds)
            {
                await conn.ExecuteAsync("UPDATE Feeds SET DisplayOrder = @DisplayOrder WHERE Id = @Id", new { feed.DisplayOrder, feed.Id }, transaction: transaction);
            }
            transaction.Commit();
        }

        public async Task UpdateFeedLastRefreshAsync(int feedId, DateTime lastRefresh)
        {
            using var conn = GetConnection();
            await conn.ExecuteAsync("UPDATE Feeds SET LastRefresh = @LastRefresh WHERE Id = @Id", new { LastRefresh = lastRefresh, Id = feedId });
        }

        public async Task UpdateFeedTitleAsync(int feedId, string title)
        {
            using var conn = GetConnection();
            await conn.ExecuteAsync("UPDATE Feeds SET Title = @Title WHERE Id = @Id", new { Title = title, Id = feedId });
        }
        
        public async Task<Feed?> GetFeedByUrlAsync(string url)
        {
            using var conn = GetConnection();
            return await conn.QuerySingleOrDefaultAsync<Feed>("SELECT * FROM Feeds WHERE Url = @Url", new { Url = url });
        }
        
        public async Task DeleteFeedAsync(int feedId)
        {
            using var conn = GetConnection();
            await conn.ExecuteAsync("DELETE FROM Articles WHERE FeedId = @FeedId", new { FeedId = feedId });
            await conn.ExecuteAsync("DELETE FROM Feeds WHERE Id = @Id", new { Id = feedId });
        }

        // --- Article Operations ---

        public async Task SaveArticlesAsync(IEnumerable<Article> articles)
        {
            using var conn = GetConnection();
            conn.Open();
            using var transaction = conn.BeginTransaction();

            // 使用 UPSERT 语法：如果 Link 已存在，则更新 Title 和 Content，但保留 IsRead 状态
            var sql = @"
                INSERT INTO Articles (FeedId, Title, Link, Content, PubDate, IsRead)
                VALUES (@FeedId, @Title, @Link, @Content, @PubDate, @IsRead)
                ON CONFLICT(Link) DO UPDATE SET 
                    Title = excluded.Title,
                    Content = excluded.Content,
                    PubDate = excluded.PubDate
            ";

            await conn.ExecuteAsync(sql, articles, transaction: transaction);
            transaction.Commit();
        }

        public async Task<IEnumerable<Article>> GetArticlesAsync(int? feedId = null, bool unreadOnly = false, string? searchQuery = null)
        {
            using var conn = GetConnection();
            var sql = "SELECT a.*, f.Title as FeedTitle FROM Articles a JOIN Feeds f ON a.FeedId = f.Id WHERE 1=1";
            var parameters = new DynamicParameters();

            if (feedId.HasValue)
            {
                sql += " AND a.FeedId = @FeedId";
                parameters.Add("FeedId", feedId.Value);
            }

            if (unreadOnly)
            {
                sql += " AND a.IsRead = 0";
            }
            
            if (!string.IsNullOrWhiteSpace(searchQuery))
            {
                sql += " AND (a.Title LIKE @Search OR a.Content LIKE @Search)";
                parameters.Add("Search", $"%{searchQuery}%");
            }

            sql += " ORDER BY a.PubDate DESC LIMIT 500"; // Limit to prevent UI freeze on large datasets

            return await conn.QueryAsync<Article>(sql, parameters);
        }

        public async Task MarkArticleReadAsync(int articleId, bool isRead)
        {
            using var conn = GetConnection();
            await conn.ExecuteAsync("UPDATE Articles SET IsRead = @IsRead WHERE Id = @Id", new { IsRead = isRead ? 1 : 0, Id = articleId });
        }

        public async Task MarkAllReadAsync(int? feedId = null)
        {
            using var conn = GetConnection();
            var sql = "UPDATE Articles SET IsRead = 1 WHERE IsRead = 0";
            if (feedId.HasValue)
            {
                sql += " AND FeedId = @FeedId";
                await conn.ExecuteAsync(sql, new { FeedId = feedId.Value });
            }
            else
            {
                await conn.ExecuteAsync(sql);
            }
        }

        public async Task<int> GetUnreadCountAsync(int feedId)
        {
            using var conn = GetConnection();
            return await conn.ExecuteScalarAsync<int>("SELECT COUNT(1) FROM Articles WHERE FeedId = @FeedId AND IsRead = 0", new { FeedId = feedId });
        }
    }
}
