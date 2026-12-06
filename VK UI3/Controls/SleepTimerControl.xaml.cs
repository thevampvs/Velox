using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using VK_UI3.Services;

namespace VK_UI3.Controls
{
    public sealed partial class SleepTimerControl : UserControl
    {
        private bool _isLoaded = false;

        public SleepTimerControl()
        {
            this.InitializeComponent();
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            _isLoaded = true;

            SleepTimerService.TimerStarted += OnTimerStateChanged;
            SleepTimerService.TimerCancelled += OnTimerStateChanged;
            SleepTimerService.TimerFinished += OnTimerStateChanged;
            SleepTimerService.TimerTicked += OnTimerTicked;

            // Настройка значений переключателей и списка
            FadeOutSwitch.IsOn = SleepTimerService.FadeOut;
            int actionIndex = (int)SleepTimerService.Action;
            if (actionIndex >= 0 && actionIndex < ActionComboBox.Items.Count)
            {
                ActionComboBox.SelectedIndex = actionIndex;
            }
            else
            {
                ActionComboBox.SelectedIndex = 0;
            }

            UpdateUi();
        }

        private void UserControl_Unloaded(object sender, RoutedEventArgs e)
        {
            _isLoaded = false;

            SleepTimerService.TimerStarted -= OnTimerStateChanged;
            SleepTimerService.TimerCancelled -= OnTimerStateChanged;
            SleepTimerService.TimerFinished -= OnTimerStateChanged;
            SleepTimerService.TimerTicked -= OnTimerTicked;
        }

        private void OnTimerStateChanged()
        {
            DispatcherQueue?.TryEnqueue(() =>
            {
                if (!_isLoaded) return;
                UpdateUi();
            });
        }

        private void OnTimerTicked(TimeSpan remaining)
        {
            DispatcherQueue?.TryEnqueue(() =>
            {
                if (!_isLoaded) return;
                UpdateCountdownText(remaining);
            });
        }

        private void UpdateUi()
        {
            if (SleepTimerService.IsActive)
            {
                SetupPanel.Visibility = Visibility.Collapsed;
                ActivePanel.Visibility = Visibility.Visible;

                UpdateCountdownText(SleepTimerService.RemainingTime);

                if (SleepTimerService.StopAtEndOfTrack)
                {
                    TargetDescText.Text = "Воспроизведение остановится в конце трека";
                }
                else if (SleepTimerService.TargetTime.HasValue)
                {
                    TargetDescText.Text = $"Остановка в {SleepTimerService.TargetTime.Value:HH:mm:ss}";
                }
                else
                {
                    TargetDescText.Text = "Музыка будет остановлена по таймеру";
                }

                string actionName = SleepTimerService.Action switch
                {
                    SleepTimerAction.PausePlayback => "Пауза",
                    SleepTimerAction.CloseApp => "Закрыть Velox",
                    SleepTimerAction.SleepPC => "Спящий режим ПК",
                    _ => "Пауза"
                };
                ActiveActionText.Text = $"Действие: {actionName}" + (SleepTimerService.FadeOut ? " (с затуханием)" : "");
            }
            else
            {
                SetupPanel.Visibility = Visibility.Visible;
                ActivePanel.Visibility = Visibility.Collapsed;
            }
        }

        private void UpdateCountdownText(TimeSpan remaining)
        {
            if (!SleepTimerService.IsActive) return;

            if (SleepTimerService.StopAtEndOfTrack && remaining == TimeSpan.Zero)
            {
                CountdownDisplay.Text = "В конце";
            }
            else
            {
                CountdownDisplay.Text = SleepTimerService.FormatRemainingTime(remaining);
            }
        }

        private void TimeSlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            if (CustomTimeText == null) return;
            int minutes = (int)e.NewValue;
            if (minutes >= 60)
            {
                int h = minutes / 60;
                int m = minutes % 60;
                CustomTimeText.Text = m > 0 ? $"{h} ч {m} мин" : $"{h} ч";
            }
            else
            {
                CustomTimeText.Text = $"{minutes} мин";
            }
        }

        private void FadeOutSwitch_Toggled(object sender, RoutedEventArgs e)
        {
            SleepTimerService.FadeOut = FadeOutSwitch.IsOn;
            SleepTimerService.SaveSettings();
        }

        private void ActionComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ActionComboBox.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
            {
                SleepTimerService.Action = (SleepTimerAction)val;
                SleepTimerService.SaveSettings();
            }
        }

        private void EndOfTrackBtn_Click(object sender, RoutedEventArgs e)
        {
            var action = (SleepTimerAction)ActionComboBox.SelectedIndex;
            SleepTimerService.StartTimerAtEndOfTrack(action, FadeOutSwitch.IsOn);
        }

        private void PresetBtn_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && int.TryParse(btn.Tag?.ToString(), out int minutes))
            {
                var action = (SleepTimerAction)ActionComboBox.SelectedIndex;
                SleepTimerService.StartTimer(TimeSpan.FromMinutes(minutes), action, FadeOutSwitch.IsOn);
            }
        }

        private void StartTimerBtn_Click(object sender, RoutedEventArgs e)
        {
            int minutes = (int)TimeSlider.Value;
            var action = (SleepTimerAction)ActionComboBox.SelectedIndex;
            SleepTimerService.StartTimer(TimeSpan.FromMinutes(minutes), action, FadeOutSwitch.IsOn);
        }

        private void AddMinutesBtn_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && int.TryParse(btn.Tag?.ToString(), out int minutes))
            {
                SleepTimerService.AddMinutes(minutes);
            }
        }

        private void CancelTimerBtn_Click(object sender, RoutedEventArgs e)
        {
            SleepTimerService.CancelTimer();
        }
    }
}
