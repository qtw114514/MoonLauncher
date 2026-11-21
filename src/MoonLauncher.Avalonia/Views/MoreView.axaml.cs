using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MoonLauncher.ViewModels.Ui.More;

namespace MoonLauncher.Avalonia.Views
{
    public partial class MoreView : UserControl
    {
        public MoreView()
        {
            AvaloniaXamlLoader.Load(this);
        }

        // 纯视觉：FAQ 展开/收起的高度与错峰动画
        private async void OnFaqClick(object sender, RoutedEventArgs args)
        {
            Button button = sender as Button;
            MoreFaqItem item = button == null ? null : button.DataContext as MoreFaqItem;
            MoreViewModel viewModel = DataContext as MoreViewModel;
            if (item == null || viewModel == null)
            {
                return;
            }

            bool wasOpen = item.IsOpen;
            viewModel.ToggleFaqCommand.Execute(item);
            TextBlock answer = FindAnswer(button);
            if (answer == null)
            {
                return;
            }

            if (!wasOpen && item.IsOpen)
            {
                await RevealAnswer(answer);
            }
            else if (wasOpen && !item.IsOpen)
            {
                await HideAnswer(answer);
            }
        }

        private static async Task RevealAnswer(TextBlock answer)
        {
            answer.IsVisible = true;
            answer.ClipToBounds = true;
            answer.MaxHeight = double.PositiveInfinity;
            double width = answer.Bounds.Width > 0 ? answer.Bounds.Width : 600;
            answer.Measure(new Size(width, double.PositiveInfinity));
            double target = answer.DesiredSize.Height;
            if (target <= 0)
            {
                answer.MaxHeight = double.PositiveInfinity;
                return;
            }

            answer.MaxHeight = 0;
            answer.Transitions = HeightTransitions();
            answer.MaxHeight = target;
            await Task.Delay(300);
            answer.MaxHeight = double.PositiveInfinity;
            answer.Opacity = 1;
        }

        private static async Task HideAnswer(TextBlock answer)
        {
            answer.IsVisible = true;
            answer.ClipToBounds = true;
            answer.MaxHeight = double.PositiveInfinity;
            double target = answer.Bounds.Height > 0 ? answer.Bounds.Height : answer.DesiredSize.Height;
            if (target <= 0)
            {
                answer.IsVisible = false;
                return;
            }

            answer.Transitions = HeightTransitions();
            answer.MaxHeight = 0;
            await Task.Delay(300);
            answer.Transitions = null;
            answer.MaxHeight = double.PositiveInfinity;
            answer.IsVisible = false;
        }

        private static Transitions HeightTransitions()
        {
            return new Transitions
            {
                new DoubleTransition
                {
                    Property = MaxHeightProperty,
                    Duration = TimeSpan.FromSeconds(0.28),
                    Easing = new SplineEasing(0.32, 0.94, 0.36, 1),
                },
            };
        }

        private static TextBlock FindAnswer(Button button)
        {
            StackPanel stack = button.Parent as StackPanel;
            if (stack == null)
            {
                Border item = button.FindAncestorOfType<Border>();
                stack = item == null ? null : item.Child as StackPanel;
            }

            if (stack == null)
            {
                return null;
            }

            foreach (Control child in stack.Children)
            {
                TextBlock text = child as TextBlock;
                if (text != null && text.Classes.Contains("mr-faq-a"))
                {
                    return text;
                }
            }

            return null;
        }
    }
}
