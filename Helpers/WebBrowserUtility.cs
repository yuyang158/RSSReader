using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using RSSReader.Models; // Need this to access Article properties

namespace RSSReader.Helpers
{
    public static class WebBrowserUtility
    {
        public static readonly DependencyProperty BindableArticleProperty =
            DependencyProperty.RegisterAttached("BindableArticle", typeof(object), typeof(WebBrowserUtility), new UIPropertyMetadata(null, BindableArticlePropertyChanged));

        public static object GetBindableArticle(DependencyObject obj)
        {
            return obj.GetValue(BindableArticleProperty);
        }

        public static void SetBindableArticle(DependencyObject obj, object value)
        {
            obj.SetValue(BindableArticleProperty, value);
        }

        public static void BindableArticlePropertyChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
        {
            if (o is System.Windows.Controls.WebBrowser browser)
            {
                string html = null;
                string baseUrl = null;

                if (e.NewValue is Article article)
                {
                    html = article.Content;
                    baseUrl = article.Link;
                }

                // If content is empty, clear browser
                if (string.IsNullOrEmpty(html))
                {
                    browser.Navigate("about:blank");
                    return;
                }

                // Ensure base URL ends with / if it's a domain, but usually it's a file.
                // Base tag works best with trailing slash for directories, but for full URL it sets the base.
                // Let's use the article link as base.
                var baseTag = !string.IsNullOrEmpty(baseUrl) ? $"<base href='{baseUrl}' />" : "";

                var styledHtml = $@"
                    <!DOCTYPE html>
                    <html>
                        <head>
                            <meta http-equiv='X-UA-Compatible' content='IE=edge' />
                            <meta charset='utf-8' />
                            {baseTag}
                            <style>
                                body {{ font-family: 'Segoe UI', sans-serif; padding: 20px; color: #333; line-height: 1.6; background-color: #fff; }}
                                img {{ max-width: 100%; height: auto; display: block; margin: 10px 0; }}
                                pre {{ background: #f4f4f4; padding: 10px; overflow-x: auto; border-radius: 4px; }}
                                blockquote {{ border-left: 4px solid #ccc; margin: 0; padding-left: 10px; color: #666; }}
                                a {{ color: #0066cc; text-decoration: none; }}
                                a:hover {{ text-decoration: underline; }}
                                p {{ margin-bottom: 10px; }}
                            </style>
                        </head>
                        <body>
                            {html}
                        </body>
                    </html>";

                try
                {
                    var tempFile = Path.Combine(Path.GetTempPath(), $"rss_article_{Guid.NewGuid()}.html");
                    File.WriteAllText(tempFile, styledHtml, Encoding.UTF8);
                    browser.Navigate(new Uri(tempFile));
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"WebBrowser error: {ex.Message}");
                    browser.NavigateToString("Error loading content.");
                }
            }
        }
    }
}
