using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace NWPLC.DemoAvalonia
{
    internal static class DialogHelper
    {
        public static async Task ShowMessageAsync(Control? anchor, string title, string message, bool isError = false)
        {
            Window? owner = null;
            if (anchor != null)
            {
                owner = TopLevel.GetTopLevel(anchor) as Window;
            }

            Window dialog = new Window
            {
                Title = title,
                Width = 440,
                MinHeight = 150,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = Brushes.White
            };

            StackPanel root = new StackPanel
            {
                Margin = new Thickness(18),
                Spacing = 14
            };

            IBrush titleColor = new SolidColorBrush(Color.FromRgb(46, 77, 123));
            if (isError)
            {
                titleColor = Brushes.Firebrick;
            }

            TextBlock lblTitle = new TextBlock
            {
                Text = title,
                FontSize = 14,
                FontWeight = FontWeight.Bold,
                Foreground = titleColor
            };

            TextBlock lblMsg = new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12.5,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59))
            };

            Button btnOk = new Button
            {
                Content = "OK",
                Width = 84,
                HorizontalAlignment = HorizontalAlignment.Right,
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            btnOk.Click += (s, e) => dialog.Close();

            root.Children.Add(lblTitle);
            root.Children.Add(lblMsg);
            root.Children.Add(btnOk);
            dialog.Content = root;

            if (owner != null)
            {
                await dialog.ShowDialog(owner);
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                dialog.Show();
            }
        }
    }
}
