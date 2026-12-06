using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Linq;
using VK_UI3.DB;
using VK_UI3.Views;
using Windows.Foundation;
using static VK_UI3.Views.SectionView;

namespace KrotosNavigationFrame
{
    public class FramesKrotos
    {
        public Storyboard Storyboard = new Storyboard();
        public Frame Frame { get; set; }

        public SectionType sectionType;
    }

    public class NavigateFrame : Grid
    {
        private List<FramesKrotos> _BackStack = new List<FramesKrotos>();

        public bool CanGoBack
        {
            get
            {
                return (_BackStack.Count > 0);
            }
        }

        private static bool AnimationsDisabled =>
            SettingsTable.GetSetting("disableNavigationAnimations")?.settingValue == "1";

        public void ClearBackStack()
        {
            foreach (var item in _BackStack)
            {
                if (item.Frame.Opacity == 0 || AnimationsDisabled)
                {
                    this.Children.Remove(item.Frame);
                }
                else
                {
                    var frame = item.Frame;
                    AnimateCompositeTransition(
                        frame,
                        fromOpacity: null, toOpacity: 0,
                        fromY: null, toY: -14,
                        fromScale: null, toScale: 0.96,
                        moveDurationMs: 180, opacityDurationMs: 180,
                        new ExponentialEase { Exponent = 4, EasingMode = EasingMode.EaseOut },
                        () => { this.Children.Remove(frame); });
                }
            }
            _BackStack.Clear();
        }

        public FramesKrotos frameCurrent { get { return currentFrame; } }

        private FramesKrotos currentFrame;

        public event NavigatedEventHandler Navigated;

        public void Navigate(Type sourcePageType, object parameter, NavigationTransitionInfo infoOverride)
        {
            bool noAnim = AnimationsDisabled;

            if (currentFrame != null)
            {
                _BackStack.Add(currentFrame);

                foreach (var item in _BackStack)
                {
                    if (item.Frame.Visibility == Visibility.Collapsed)
                        continue;

                    if (noAnim)
                    {
                        item.Frame.Opacity = 0;
                        item.Frame.Visibility = Visibility.Collapsed;
                    }
                    else
                    {
                        var f = item.Frame;
                        AnimateCompositeTransition(
                            f,
                            fromOpacity: null, toOpacity: 0,
                            fromY: null, toY: -18,
                            fromScale: null, toScale: 0.94,
                            moveDurationMs: 220, opacityDurationMs: 200,
                            new ExponentialEase { Exponent = 4, EasingMode = EasingMode.EaseOut },
                            () => { f.Visibility = Visibility.Collapsed; });
                    }
                }
            }

            this.DispatcherQueue.TryEnqueue(() =>
            {
                var transform = new CompositeTransform
                {
                    TranslateY = noAnim ? 0 : 44,
                    ScaleX = noAnim ? 1 : 0.94,
                    ScaleY = noAnim ? 1 : 0.94
                };
                Frame frame = new Frame
                {
                    Opacity = noAnim ? 1 : 0,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = transform
                };

                // Добавляем новый фрейм поверх старых
                this.Children.Add(frame);

                currentFrame = new FramesKrotos() { Frame = frame };
                if (parameter is WaitParameters waitParameters)
                {
                    currentFrame.sectionType = waitParameters.sectionType;
                }

                frame.Visibility = Visibility.Visible;
                if (!noAnim)
                {
                    AnimateCompositeTransition(
                        frame,
                        fromOpacity: 0, toOpacity: 1,
                        fromY: 44, toY: 0,
                        fromScale: 0.94, toScale: 1.0,
                        moveDurationMs: 380, opacityDurationMs: 240,
                        new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut },
                        null);
                }

                currentFrame.Frame.Navigate(sourcePageType, parameter, noAnim ? new SuppressNavigationTransitionInfo() : infoOverride);
                Navigated?.Invoke(this, null);
            });
        }

        public void GoBack()
        {
            if (!this.CanGoBack)
                return;

            bool noAnim = AnimationsDisabled;

            if (currentFrame != null)
            {
                var curr = currentFrame;
                if (noAnim)
                {
                    this.Children.Remove(curr.Frame);
                    _BackStack.Remove(curr);
                }
                else
                {
                    AnimateCompositeTransition(
                        curr.Frame,
                        fromOpacity: null, toOpacity: 0,
                        fromY: 0, toY: 40,
                        fromScale: 1.0, toScale: 0.94,
                        moveDurationMs: 220, opacityDurationMs: 200,
                        new ExponentialEase { Exponent = 4, EasingMode = EasingMode.EaseOut },
                        () =>
                        {
                            this.Children.Remove(curr.Frame);
                            _BackStack.Remove(curr);
                        });
                }

                // Показываем предыдущий фрейм
                currentFrame = _BackStack.Last();
                _BackStack.Remove(currentFrame);

                currentFrame.Frame.Visibility = Visibility.Visible;
                if (noAnim)
                {
                    currentFrame.Frame.Opacity = 1;
                    if (currentFrame.Frame.RenderTransform is CompositeTransform ct)
                    {
                        ct.TranslateY = 0;
                        ct.ScaleX = 1;
                        ct.ScaleY = 1;
                    }
                }
                else
                {
                    AnimateCompositeTransition(
                        currentFrame.Frame,
                        fromOpacity: 0, toOpacity: 1,
                        fromY: -22, toY: 0,
                        fromScale: 0.94, toScale: 1.0,
                        moveDurationMs: 340, opacityDurationMs: 220,
                        new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseOut },
                        null);
                }

                Navigated?.Invoke(this, null);
            }
        }

        private static void AnimateCompositeTransition(
            UIElement target,
            double? fromOpacity,
            double toOpacity,
            double? fromY,
            double? toY,
            double? fromScale,
            double? toScale,
            double moveDurationMs,
            double opacityDurationMs,
            EasingFunctionBase moveEase,
            Action onCompleted)
        {
            var fadeEase = new CubicEase { EasingMode = EasingMode.EaseOut };
            var moveDuration = TimeSpan.FromMilliseconds(moveDurationMs);
            var opacityDuration = TimeSpan.FromMilliseconds(opacityDurationMs);

            var storyboard = new Storyboard();
            var opacityAnim = new DoubleAnimation
            {
                From = fromOpacity,
                To = toOpacity,
                Duration = opacityDuration,
                EasingFunction = fadeEase
            };
            Storyboard.SetTarget(opacityAnim, target);
            Storyboard.SetTargetProperty(opacityAnim, "Opacity");
            storyboard.Children.Add(opacityAnim);

            if (target.RenderTransform is not CompositeTransform transform)
            {
                transform = new CompositeTransform();
                target.RenderTransformOrigin = new Point(0.5, 0.5);
                target.RenderTransform = transform;
            }

            if (fromY.HasValue)
                transform.TranslateY = fromY.Value;

            if (toY.HasValue)
            {
                var moveAnim = new DoubleAnimation
                {
                    From = fromY,
                    To = toY.Value,
                    Duration = moveDuration,
                    EasingFunction = moveEase
                };
                Storyboard.SetTarget(moveAnim, transform);
                Storyboard.SetTargetProperty(moveAnim, "TranslateY");
                storyboard.Children.Add(moveAnim);
            }

            if (fromScale.HasValue)
            {
                transform.ScaleX = fromScale.Value;
                transform.ScaleY = fromScale.Value;
            }

            if (toScale.HasValue)
            {
                var scaleXAnim = new DoubleAnimation
                {
                    From = fromScale,
                    To = toScale.Value,
                    Duration = moveDuration,
                    EasingFunction = moveEase
                };
                Storyboard.SetTarget(scaleXAnim, transform);
                Storyboard.SetTargetProperty(scaleXAnim, "ScaleX");
                storyboard.Children.Add(scaleXAnim);

                var scaleYAnim = new DoubleAnimation
                {
                    From = fromScale,
                    To = toScale.Value,
                    Duration = moveDuration,
                    EasingFunction = moveEase
                };
                Storyboard.SetTarget(scaleYAnim, transform);
                Storyboard.SetTargetProperty(scaleYAnim, "ScaleY");
                storyboard.Children.Add(scaleYAnim);
            }

            if (onCompleted != null)
            {
                storyboard.Completed += (s, e) => onCompleted();
            }

            storyboard.Begin();
        }
    }
}
