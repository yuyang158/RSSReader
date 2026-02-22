using System;
using System.Windows;
using System.Diagnostics;
using Microsoft.Web.WebView2.Wpf;
using RSSReader.Models;

namespace RSSReader.Helpers
{
    public static class WebView2Utility
    {
        public static readonly DependencyProperty BindableArticleProperty =
            DependencyProperty.RegisterAttached("BindableArticle", typeof(object), typeof(WebView2Utility), new UIPropertyMetadata(null, BindableArticlePropertyChanged));

        public static object GetBindableArticle(DependencyObject obj)
        {
            return obj.GetValue(BindableArticleProperty);
        }

        public static void SetBindableArticle(DependencyObject obj, object value)
        {
            obj.SetValue(BindableArticleProperty, value);
        }

        public static async void BindableArticlePropertyChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
        {
            if (o is WebView2 webView)
            {
                // Ensure CoreWebView2 is initialized
                if (webView.CoreWebView2 == null)
                {
                    await webView.EnsureCoreWebView2Async();
                    webView.CoreWebView2.NewWindowRequested += (s, args) =>
                    {
                        args.Handled = true; // Prevent WebView2 from opening new window
                        try
                        {
                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(args.Uri) { UseShellExecute = true });
                        }
                        catch { }
                    };
                }

                string html = null;
                string baseUrl = null;

                if (e.NewValue is Article article)
                {
                    html = article.Content;
                    baseUrl = article.Link;
                }

                if (string.IsNullOrEmpty(html))
                {
                    webView.NavigateToString("<html><body></body></html>");
                    return;
                }

                var baseTag = !string.IsNullOrEmpty(baseUrl) ? $"<base href='{baseUrl}' target='_blank' />" : "<base target='_blank' />";

                // Modern CSS and responsive images
                var styledHtml = $@"
                    <!DOCTYPE html>
                    <html>
                        <head>
                            <meta charset='utf-8' />
                            <meta name='viewport' content='width=device-width, initial-scale=1.0'>
                            {baseTag}
                            <style>
                                body {{ 
                                    font-family: 'Segoe UI', system-ui, -apple-system, sans-serif; 
                                    padding: 20px; 
                                    color: #333; 
                                    line-height: 1.6; 
                                    max-width: 800px; 
                                    margin: 0 auto;
                                }}
                                img {{ 
                                    max-width: 100%; 
                                    height: auto; 
                                    display: block; 
                                    margin: 15px 0; 
                                    border-radius: 4px;
                                }}
                                pre {{ 
                                    background: #f4f4f4; 
                                    padding: 15px; 
                                    overflow-x: auto; 
                                    border-radius: 4px; 
                                    font-family: Consolas, monospace;
                                }}
                                blockquote {{ 
                                    border-left: 4px solid #2D72D9; 
                                    margin: 0; 
                                    padding-left: 15px; 
                                    color: #555; 
                                    background: #f9f9f9;
                                    padding: 10px 15px;
                                }}
                                a {{ color: #0066cc; text-decoration: none; }}
                                a:hover {{ text-decoration: underline; }}
                                h1, h2, h3 {{ color: #222; margin-top: 1.5em; }}
                                table {{ border-collapse: collapse; width: 100%; margin: 15px 0; }}
                                th, td {{ border: 1px solid #ddd; padding: 8px; }}
                                th {{ background-color: #f2f2f2; text-align: left; }}
                            </style>
                        </head>
                        <body>
                            {html}
                            <script>
                                // Optional: handle link clicks to open in default browser
                                document.addEventListener('click', function(e) {{
                                    if (e.target.tagName === 'A' && e.target.href) {{
                                        e.preventDefault();
                                        window.chrome.webview.postMessage({{ type: 'openLink', url: e.target.href }});
                                    }}
                                }});
                            </script>
                        </body>
                    </html>";

                webView.NavigateToString(styledHtml);
            }
        }
    }
}
