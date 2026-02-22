using System.Windows;

namespace RSSReader
{
    public partial class AddFeedWindow : Window
    {
        public string FeedUrl { get; private set; } = string.Empty;

        public AddFeedWindow()
        {
            InitializeComponent();
            // 让文本框自动获取焦点
            Loaded += (s, e) => UrlTextBox.Focus();
        }

        private void AddButton_Click(object sender, RoutedEventArgs e)
        {
            FeedUrl = UrlTextBox.Text;
            DialogResult = true; // 设置 DialogResult 为 true 并关闭窗口
            Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false; // 设置 DialogResult 为 false 并关闭窗口
            Close();
        }
    }
}
