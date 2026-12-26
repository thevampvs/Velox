using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using MusicX.Services.Player.Sources;
using System;
using System.Collections.Generic;
using System.Globalization;
using VK_UI3.DB;
using VK_UI3.Services;

namespace VK_UI3.Views.ModalsPages;

public sealed partial class EqualizerControlPage : UserControl
{
    public event EventHandler CloseRequested;

    private bool _isLoaded = false;
    private bool _isSyncing = false;
    private bool _isAdvComp = false;
    private bool _isPopulatingPresets = false;
    private bool _isApplyingPreset = false;

    private readonly SolidColorBrush _accentBrush;
    private readonly SolidColorBrush _transparentBrush = new(Colors.Transparent);
    private readonly SolidColorBrush _whiteBrush = new(Colors.White);

    public EqualizerControlPage()
    {
        this.InitializeComponent();

        _accentBrush = (Application.Current.Resources["AccentAAFillColorDefaultBrush"] as SolidColorBrush)
                       ?? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 215));

        LoadAllSettings();
        PopulatePresetsList();

        Equalizer.EqualizerChanged += Equalizer_EqualizerChanged;

        var lastTab = SettingsTable.GetSetting("Audio_Last_Tab", "1")?.settingValue;
        if (int.TryParse(lastTab, out int ti))
            SelectTab(Math.Clamp(ti, 0, 3));
        else
            SelectTab(1);

        _isLoaded = true;
    }

    #region Tab Switching

    private void SelectTab(int index)
    {
        PanelSpeedPitch.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        PanelEqualizer.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        PanelEffects.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
        PanelCrossfade.Visibility = index == 3 ? Visibility.Visible : Visibility.Collapsed;

        UpdateButtonState(TabSpeedPitchBtn, index == 0);
        UpdateButtonState(TabEqBtn, index == 1);
        UpdateButtonState(TabEffectsBtn, index == 2);
        UpdateButtonState(TabCrossfadeBtn, index == 3);

        if (_isLoaded)
        {
            SettingsTable.SetSetting("Audio_Last_Tab", index.ToString());
        }
    }

    private void UpdateButtonState(Button btn, bool isActive)
    {
        btn.Background = isActive ? _accentBrush : _transparentBrush;
        if (btn.Content is StackPanel sp)
        {
            foreach (var child in sp.Children)
            {
                if (child is TextBlock tb)
                {
                    tb.FontWeight = isActive ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
                    if (isActive) tb.Foreground = _whiteBrush;
                    else tb.ClearValue(TextBlock.ForegroundProperty);
                }
                else if (child is FontIcon fi)
                {
                    if (isActive) fi.Foreground = _whiteBrush;
                    else fi.ClearValue(FontIcon.ForegroundProperty);
                }
            }
        }
    }

    private void TabSpeedPitchBtn_Click(object sender, RoutedEventArgs e) => SelectTab(0);
    private void TabEqBtn_Click(object sender, RoutedEventArgs e) => SelectTab(1);
    private void TabEffectsBtn_Click(object sender, RoutedEventArgs e) => SelectTab(2);
    private void TabCrossfadeBtn_Click(object sender, RoutedEventArgs e) => SelectTab(3);

    #endregion

    #region Loading & Saving Settings

    private void LoadAllSettings()
    {
        var ci = CultureInfo.InvariantCulture;

        // Master switch
        var master = SettingsTable.GetSetting("Audio_MasterProcessingEnabled", "1");
        MasterEnableSwitch.IsOn = master.settingValue == "1";

        // Speed & Pitch
        var speedSetting = SettingsTable.GetSetting("Audio_PlaybackSpeed", "1.0");
        if (double.TryParse(speedSetting?.settingValue, NumberStyles.Float, ci, out double sp))
            SpeedSlider.Value = Math.Clamp(sp, 0.5, 2.0);

        var pitchSetting = SettingsTable.GetSetting("Audio_PitchSemitones", "0");
        if (double.TryParse(pitchSetting?.settingValue, NumberStyles.Float, ci, out double ps))
            PitchSlider.Value = Math.Clamp(ps, -12.0, 12.0);

        var linkSetting = SettingsTable.GetSetting("Audio_LinkSpeedPitch", "0");
        SyncSpeedPitchSwitch.IsOn = linkSetting?.settingValue == "1";
        UpdateSpeedPitchLabels();

        // Equalizer bands & preamp loaded from saved settings
        Equalizer.LoadSettings();

        // Compressor
        var compEnabled = SettingsTable.GetSetting("Audio_Compressor_Enabled", "0");
        CompEnableSwitch.IsOn = compEnabled?.settingValue == "1";

        var compAdv = SettingsTable.GetSetting("Audio_Compressor_Advanced", "0");
        _isAdvComp = compAdv?.settingValue == "1";
        UpdateCompModeView();

        if (double.TryParse(SettingsTable.GetSetting("Audio_Compressor_BassBoost", "0")?.settingValue, NumberStyles.Float, ci, out double bb))
            BassBoostSlider.Value = bb;
        if (double.TryParse(SettingsTable.GetSetting("Audio_Compressor_TrebleBoost", "0")?.settingValue, NumberStyles.Float, ci, out double tb))
            TrebleBoostSlider.Value = tb;
        if (double.TryParse(SettingsTable.GetSetting("Audio_Compressor_Punch", "0")?.settingValue, NumberStyles.Float, ci, out double punch))
            PunchSlider.Value = punch;

        if (double.TryParse(SettingsTable.GetSetting("Audio_Compressor_Threshold", "-12")?.settingValue, NumberStyles.Float, ci, out double cth))
            CompThreshSlider.Value = cth;
        if (double.TryParse(SettingsTable.GetSetting("Audio_Compressor_Ratio", "4")?.settingValue, NumberStyles.Float, ci, out double crt))
            CompRatioSlider.Value = crt;
        if (double.TryParse(SettingsTable.GetSetting("Audio_Compressor_Attack", "20")?.settingValue, NumberStyles.Float, ci, out double catk))
            CompAttackSlider.Value = catk;
        if (double.TryParse(SettingsTable.GetSetting("Audio_Compressor_Release", "250")?.settingValue, NumberStyles.Float, ci, out double crel))
            CompReleaseSlider.Value = crel;
        if (double.TryParse(SettingsTable.GetSetting("Audio_Compressor_Makeup", "0")?.settingValue, NumberStyles.Float, ci, out double cmk))
            CompMakeupSlider.Value = cmk;

        UpdateCompressorLabels();

        // Limiter
        var limEnabled = SettingsTable.GetSetting("Audio_Limiter_Enabled", "0");
        LimiterEnableSwitch.IsOn = limEnabled?.settingValue == "1";
        if (double.TryParse(SettingsTable.GetSetting("Audio_Limiter_Ceiling", "-0.5")?.settingValue, NumberStyles.Float, ci, out double lceil))
            LimiterCeilSlider.Value = lceil;
        if (double.TryParse(SettingsTable.GetSetting("Audio_Limiter_Release", "50")?.settingValue, NumberStyles.Float, ci, out double lrel))
            LimiterRelSlider.Value = lrel;

        UpdateLimiterLabels();

        // Reverb
        var revEnabled = SettingsTable.GetSetting("Audio_Reverb_Enabled", "0");
        ReverbEnableSwitch.IsOn = revEnabled?.settingValue == "1";
        if (double.TryParse(SettingsTable.GetSetting("Audio_Reverb_RoomSize", "0.5")?.settingValue, NumberStyles.Float, ci, out double rsize))
            ReverbRoomSlider.Value = rsize * 100.0;
        if (double.TryParse(SettingsTable.GetSetting("Audio_Reverb_Damping", "0.5")?.settingValue, NumberStyles.Float, ci, out double rdamp))
            ReverbDampSlider.Value = rdamp * 100.0;
        if (double.TryParse(SettingsTable.GetSetting("Audio_Reverb_Wet", "0.25")?.settingValue, NumberStyles.Float, ci, out double rwet))
            ReverbWetSlider.Value = rwet * 100.0;

        UpdateReverbLabels();

        // 8D Audio
        var eightDEnabled = SettingsTable.GetSetting("Audio_8D_Enabled", "0");
        EightDEnableSwitch.IsOn = eightDEnabled?.settingValue == "1";
        if (double.TryParse(SettingsTable.GetSetting("Audio_8D_SpeedHz", "0.15")?.settingValue, NumberStyles.Float, ci, out double edSpeed))
            EightDSpeedSlider.Value = Math.Clamp(edSpeed, 0.05, 0.60);
        if (double.TryParse(SettingsTable.GetSetting("Audio_8D_Amount", "0.85")?.settingValue, NumberStyles.Float, ci, out double edAmt))
            EightDAmountSlider.Value = Math.Clamp(edAmt * 100.0, 10, 100);
        Update8DLabels();

        // Loudness Normalization
        var normEnabled = SettingsTable.GetSetting("Audio_LoudnessNorm_Enabled", "0");
        if (LoudnessNormEnableSwitch != null)
            LoudnessNormEnableSwitch.IsOn = normEnabled?.settingValue == "1";

        // Crossfade
        var cf = SettingsTable.GetSetting("crossfadeEnabled", "1");
        CrossfadeEnableSwitch.IsOn = cf.settingValue != "0";

        var cfMs = SettingsTable.GetSetting("crossfadeDurationMs", "2000");
        if (int.TryParse(cfMs?.settingValue, out int ms))
        {
            CrossfadeDurationSlider.Value = Math.Clamp((int)Math.Round(ms / 1000.0), 1, 15);
        }
        else
        {
            CrossfadeDurationSlider.Value = 2;
        }
        UpdateCrossfadeLabel();
    }

    private void SaveAllSettings()
    {
        var ci = CultureInfo.InvariantCulture;

        SettingsTable.SetSetting("Audio_MasterProcessingEnabled", MasterEnableSwitch.IsOn ? "1" : "0");

        // Speed & Pitch
        SettingsTable.SetSetting("Audio_PlaybackSpeed", SpeedSlider.Value.ToString("0.00", ci));
        SettingsTable.SetSetting("Audio_PitchSemitones", PitchSlider.Value.ToString("0", ci));
        SettingsTable.SetSetting("Audio_LinkSpeedPitch", SyncSpeedPitchSwitch.IsOn ? "1" : "0");

        // EQ
        Equalizer.SaveSettings();
        SettingsTable.SetSetting("Equalizer_Enabled", MasterEnableSwitch.IsOn ? "1" : "0");

        // Compressor
        SettingsTable.SetSetting("Audio_Compressor_Enabled", CompEnableSwitch.IsOn ? "1" : "0");
        SettingsTable.SetSetting("Audio_Compressor_Advanced", _isAdvComp ? "1" : "0");
        SettingsTable.SetSetting("Audio_Compressor_BassBoost", BassBoostSlider.Value.ToString("0.0", ci));
        SettingsTable.SetSetting("Audio_Compressor_TrebleBoost", TrebleBoostSlider.Value.ToString("0.0", ci));
        SettingsTable.SetSetting("Audio_Compressor_Punch", PunchSlider.Value.ToString("0", ci));

        SettingsTable.SetSetting("Audio_Compressor_Threshold", CompThreshSlider.Value.ToString("0.0", ci));
        SettingsTable.SetSetting("Audio_Compressor_Ratio", CompRatioSlider.Value.ToString("0.0", ci));
        SettingsTable.SetSetting("Audio_Compressor_Attack", CompAttackSlider.Value.ToString("0", ci));
        SettingsTable.SetSetting("Audio_Compressor_Release", CompReleaseSlider.Value.ToString("0", ci));
        SettingsTable.SetSetting("Audio_Compressor_Makeup", CompMakeupSlider.Value.ToString("0.0", ci));

        // Limiter
        SettingsTable.SetSetting("Audio_Limiter_Enabled", LimiterEnableSwitch.IsOn ? "1" : "0");
        SettingsTable.SetSetting("Audio_Limiter_Ceiling", LimiterCeilSlider.Value.ToString("0.0", ci));
        SettingsTable.SetSetting("Audio_Limiter_Release", LimiterRelSlider.Value.ToString("0", ci));

        // Reverb
        SettingsTable.SetSetting("Audio_Reverb_Enabled", ReverbEnableSwitch.IsOn ? "1" : "0");
        SettingsTable.SetSetting("Audio_Reverb_RoomSize", (ReverbRoomSlider.Value / 100.0).ToString("0.00", ci));
        SettingsTable.SetSetting("Audio_Reverb_Damping", (ReverbDampSlider.Value / 100.0).ToString("0.00", ci));
        double wet = ReverbWetSlider.Value / 100.0;
        SettingsTable.SetSetting("Audio_Reverb_Wet", wet.ToString("0.00", ci));
        SettingsTable.SetSetting("Audio_Reverb_Dry", (1.0 - wet).ToString("0.00", ci));

        // 8D Audio
        SettingsTable.SetSetting("Audio_8D_Enabled", EightDEnableSwitch.IsOn ? "1" : "0");
        SettingsTable.SetSetting("Audio_8D_SpeedHz", EightDSpeedSlider.Value.ToString("0.00", ci));
        SettingsTable.SetSetting("Audio_8D_Amount", (EightDAmountSlider.Value / 100.0).ToString("0.00", ci));

        // Loudness Normalization
        if (LoudnessNormEnableSwitch != null)
            SettingsTable.SetSetting("Audio_LoudnessNorm_Enabled", LoudnessNormEnableSwitch.IsOn ? "1" : "0");

        // Crossfade
        SettingsTable.SetSetting("crossfadeEnabled", CrossfadeEnableSwitch.IsOn ? "1" : "0");
        SettingsTable.SetSetting("crossfadeDurationMs", ((int)(CrossfadeDurationSlider.Value * 1000)).ToString());
    }

    #endregion

    #region Speed & Pitch

    private void SpeedSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_isLoaded || _isSyncing) return;

        if (SyncSpeedPitchSwitch.IsOn)
        {
            _isSyncing = true;
            try
            {
                // Speed to Semitones: semitones = 12 * log2(speed)
                double semitones = 12.0 * Math.Log2(SpeedSlider.Value);
                PitchSlider.Value = Math.Clamp(Math.Round(semitones), -12.0, 12.0);
            }
            finally
            {
                _isSyncing = false;
            }
        }

        UpdateSpeedPitchLabels();
    }

    private void PitchSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_isLoaded || _isSyncing) return;

        if (SyncSpeedPitchSwitch.IsOn)
        {
            _isSyncing = true;
            try
            {
                // Semitones to Speed: speed = 2^(semitones / 12)
                double speed = Math.Pow(2.0, PitchSlider.Value / 12.0);
                SpeedSlider.Value = Math.Clamp(Math.Round(speed * 20.0) / 20.0, 0.5, 2.0);
            }
            finally
            {
                _isSyncing = false;
            }
        }

        UpdateSpeedPitchLabels();
    }

    private void SyncSpeedPitchSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_isLoaded) return;
        if (SyncSpeedPitchSwitch.IsOn)
        {
            // Sync pitch to current speed
            _isSyncing = true;
            try
            {
                double semitones = 12.0 * Math.Log2(SpeedSlider.Value);
                PitchSlider.Value = Math.Clamp(Math.Round(semitones), -12.0, 12.0);
            }
            finally
            {
                _isSyncing = false;
            }
            UpdateSpeedPitchLabels();
        }
    }

    private void QuickSpeed_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
        {
            SpeedSlider.Value = val;
        }
    }

    private void QuickPitch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
        {
            PitchSlider.Value = val;
        }
    }

    private void ResetSpeedPitchBtn_Click(object sender, RoutedEventArgs e)
    {
        _isSyncing = true;
        try
        {
            SpeedSlider.Value = 1.0;
            PitchSlider.Value = 0.0;
        }
        finally
        {
            _isSyncing = false;
        }
        UpdateSpeedPitchLabels();
    }

    private void UpdateSpeedPitchLabels()
    {
        if (SpeedValueText != null)
            SpeedValueText.Text = SpeedSlider.Value.ToString("0.00") + "x";

        if (PitchValueText != null)
        {
            int p = (int)Math.Round(PitchSlider.Value);
            if (p == 0) PitchValueText.Text = "0 полутонов (Оригинал)";
            else if (p > 0) PitchValueText.Text = $"+{p} полутон{(p == 1 ? "" : (p <= 4 ? "а" : "ов"))}";
            else PitchValueText.Text = $"{p} полутон{((p == -1) ? "" : (Math.Abs(p) <= 4 ? "а" : "ов"))}";
        }
    }

    #endregion

    #region Equalizer & Presets

    private void PopulatePresetsList(string selectPresetName = null)
    {
        _isPopulatingPresets = true;
        try
        {
            PresetComboBox.Items.Clear();

            // Custom item (used when user manually edits sliders)
            PresetComboBox.Items.Add(new ComboBoxItem { Content = "Пользовательский (Ручная настройка)", Tag = "Custom" });

            // Built-in presets
            PresetComboBox.Items.Add(new ComboBoxItem { Content = "Плоский (0 dB)", Tag = "Flat" });
            PresetComboBox.Items.Add(new ComboBoxItem { Content = "Бассбуст (Bass Boost)", Tag = "BassBoost" });
            PresetComboBox.Items.Add(new ComboBoxItem { Content = "Рок (Rock)", Tag = "Rock" });
            PresetComboBox.Items.Add(new ComboBoxItem { Content = "Электроника (Electronic)", Tag = "Electronic" });
            PresetComboBox.Items.Add(new ComboBoxItem { Content = "Вокал (Vocal)", Tag = "Vocal" });
            PresetComboBox.Items.Add(new ComboBoxItem { Content = "Хип-хоп (Hip-Hop)", Tag = "HipHop" });
            PresetComboBox.Items.Add(new ComboBoxItem { Content = "Поп (Pop)", Tag = "Pop" });
            PresetComboBox.Items.Add(new ComboBoxItem { Content = "Классика (Classical)", Tag = "Classical" });
            PresetComboBox.Items.Add(new ComboBoxItem { Content = "Джаз (Jazz)", Tag = "Jazz" });
            PresetComboBox.Items.Add(new ComboBoxItem { Content = "Акустика (Acoustic)", Tag = "Acoustic" });

            // User presets
            var customList = EqualizerControl.LoadCustomPresets();
            foreach (var cp in customList)
            {
                PresetComboBox.Items.Add(new ComboBoxItem { Content = $"⭐ {cp.Name}", Tag = cp.Name });
            }

            string target = selectPresetName ?? SettingsTable.GetSetting("Audio_Last_Preset", "Custom")?.settingValue ?? "Custom";

            int selectedIndex = 0; // Default to Custom if not found
            for (int i = 0; i < PresetComboBox.Items.Count; i++)
            {
                if (PresetComboBox.Items[i] is ComboBoxItem item && item.Tag is string tag && tag.Equals(target, StringComparison.OrdinalIgnoreCase))
                {
                    selectedIndex = i;
                    break;
                }
            }

            PresetComboBox.SelectedIndex = selectedIndex;

            // Enable delete button only if it's a user preset
            bool isCustom = customList.Exists(p => p.Name.Equals(target, StringComparison.OrdinalIgnoreCase));
            DeletePresetBtn.IsEnabled = isCustom;
        }
        finally
        {
            _isPopulatingPresets = false;
        }
    }

    private void PresetComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Equalizer == null || _isPopulatingPresets) return;
        if (PresetComboBox.SelectedItem is ComboBoxItem item && item.Tag is string presetName)
        {
            if (presetName == "Custom")
            {
                DeletePresetBtn.IsEnabled = false;
                SettingsTable.SetSetting("Audio_Last_Preset", "Custom");
                return;
            }

            _isApplyingPreset = true;
            try
            {
                Equalizer.ApplyPreset(presetName);
            }
            finally
            {
                _isApplyingPreset = false;
            }

            SettingsTable.SetSetting("Audio_Last_Preset", presetName);

            var customList = EqualizerControl.LoadCustomPresets();
            bool isCustom = customList.Exists(p => p.Name.Equals(presetName, StringComparison.OrdinalIgnoreCase));
            DeletePresetBtn.IsEnabled = isCustom;
        }
    }

    private void Equalizer_EqualizerChanged(object sender, EventArgs e)
    {
        if (_isPopulatingPresets || _isApplyingPreset) return;

        // If user changed sliders while a built-in preset was selected, switch to "Custom"
        if (PresetComboBox.SelectedItem is ComboBoxItem item && item.Tag is string tag)
        {
            var customList = EqualizerControl.LoadCustomPresets();
            bool isCustom = customList.Exists(p => p.Name.Equals(tag, StringComparison.OrdinalIgnoreCase));

            // If it was a built-in preset, mark it as Custom so user knows it's tweaked
            if (!isCustom && tag != "Custom")
            {
                _isPopulatingPresets = true;
                try
                {
                    PresetComboBox.SelectedIndex = 0; // "Custom"
                    DeletePresetBtn.IsEnabled = false;
                    SettingsTable.SetSetting("Audio_Last_Preset", "Custom");
                }
                finally
                {
                    _isPopulatingPresets = false;
                }
            }
            // If it was a user custom preset (isCustom == true), keep it selected so it auto-saves upon Apply!
        }
    }

    private void SavePresetBtn_Click(object sender, RoutedEventArgs e)
    {
        string name = CustomPresetNameBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(name)) return;

        Equalizer.SaveCurrentAsCustomPreset(name);
        CustomPresetNameBox.Text = string.Empty;

        // Refresh combobox and select newly saved preset
        PopulatePresetsList(name);
        SettingsTable.SetSetting("Audio_Last_Preset", name);
    }

    private void DeletePresetBtn_Click(object sender, RoutedEventArgs e)
    {
        if (PresetComboBox.SelectedItem is ComboBoxItem item && item.Tag is string presetName)
        {
            if (EqualizerControl.DeleteCustomPreset(presetName))
            {
                PopulatePresetsList("Custom");
                SettingsTable.SetSetting("Audio_Last_Preset", "Custom");
            }
        }
    }

    private void ResetEqBandsBtn_Click(object sender, RoutedEventArgs e)
    {
        _isApplyingPreset = true;
        try
        {
            Equalizer.ResetAll();
        }
        finally
        {
            _isApplyingPreset = false;
        }

        for (int i = 0; i < PresetComboBox.Items.Count; i++)
        {
            if (PresetComboBox.Items[i] is ComboBoxItem item && item.Tag is string tag && tag == "Flat")
            {
                PresetComboBox.SelectedIndex = i;
                SettingsTable.SetSetting("Audio_Last_Preset", "Flat");
                break;
            }
        }
    }

    #endregion

    #region Effects: Compressor, Limiter, Reverb

    private void CompEnableSwitch_Toggled(object sender, RoutedEventArgs e) { }
    private void LimiterEnableSwitch_Toggled(object sender, RoutedEventArgs e) { }
    private void ReverbEnableSwitch_Toggled(object sender, RoutedEventArgs e) { }

    private void CompModeDefaultBtn_Click(object sender, RoutedEventArgs e)
    {
        _isAdvComp = false;
        UpdateCompModeView();
    }

    private void CompModeAdvBtn_Click(object sender, RoutedEventArgs e)
    {
        _isAdvComp = true;
        UpdateCompModeView();
    }

    private void UpdateCompModeView()
    {
        CompDefaultPanel.Visibility = !_isAdvComp ? Visibility.Visible : Visibility.Collapsed;
        CompAdvPanel.Visibility = _isAdvComp ? Visibility.Visible : Visibility.Collapsed;

        CompModeDefaultBtn.Background = !_isAdvComp ? _accentBrush : _transparentBrush;
        CompModeDefaultBtn.Foreground = !_isAdvComp ? _whiteBrush : (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"];

        CompModeAdvBtn.Background = _isAdvComp ? _accentBrush : _transparentBrush;
        CompModeAdvBtn.Foreground = _isAdvComp ? _whiteBrush : (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"];
    }

    private void BassBoostSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e) => UpdateCompressorLabels();
    private void TrebleBoostSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e) => UpdateCompressorLabels();
    private void PunchSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e) => UpdateCompressorLabels();
    private void CompThreshSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e) => UpdateCompressorLabels();
    private void CompRatioSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e) => UpdateCompressorLabels();
    private void CompAttackSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e) => UpdateCompressorLabels();
    private void CompReleaseSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e) => UpdateCompressorLabels();
    private void CompMakeupSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e) => UpdateCompressorLabels();

    private void UpdateCompressorLabels()
    {
        if (BassBoostValText != null) BassBoostValText.Text = (BassBoostSlider.Value > 0 ? "+" : "") + BassBoostSlider.Value.ToString("0.0") + " dB";
        if (TrebleBoostValText != null) TrebleBoostValText.Text = (TrebleBoostSlider.Value > 0 ? "+" : "") + TrebleBoostSlider.Value.ToString("0.0") + " dB";
        if (PunchValText != null) PunchValText.Text = ((int)PunchSlider.Value) + "%";

        if (CompThreshValText != null) CompThreshValText.Text = CompThreshSlider.Value.ToString("0.0") + " dB";
        if (CompRatioValText != null) CompRatioValText.Text = CompRatioSlider.Value.ToString("0.0") + ":1";
        if (CompAttackValText != null) CompAttackValText.Text = ((int)CompAttackSlider.Value) + " мс";
        if (CompReleaseValText != null) CompReleaseValText.Text = ((int)CompReleaseSlider.Value) + " мс";
        if (CompMakeupValText != null) CompMakeupValText.Text = (CompMakeupSlider.Value > 0 ? "+" : "") + CompMakeupSlider.Value.ToString("0.0") + " dB";
    }

    private void LimiterCeilSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e) => UpdateLimiterLabels();
    private void LimiterRelSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e) => UpdateLimiterLabels();

    private void UpdateLimiterLabels()
    {
        if (LimiterCeilValText != null) LimiterCeilValText.Text = LimiterCeilSlider.Value.ToString("0.0") + " dB";
        if (LimiterRelValText != null) LimiterRelValText.Text = ((int)LimiterRelSlider.Value) + " мс";
    }

    private void ReverbRoomSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e) => UpdateReverbLabels();
    private void ReverbDampSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e) => UpdateReverbLabels();
    private void ReverbWetSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e) => UpdateReverbLabels();

    private void UpdateReverbLabels()
    {
        if (ReverbRoomValText != null) ReverbRoomValText.Text = ((int)ReverbRoomSlider.Value) + "%";
        if (ReverbDampValText != null) ReverbDampValText.Text = ((int)ReverbDampSlider.Value) + "%";
        if (ReverbWetValText != null) ReverbWetValText.Text = ((int)ReverbWetSlider.Value) + "% Wet";
    }

    private void EightDEnableSwitch_Toggled(object sender, RoutedEventArgs e) { }
    private void LoudnessNormEnableSwitch_Toggled(object sender, RoutedEventArgs e) { }
    private void EightDSpeedSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e) => Update8DLabels();
    private void EightDAmountSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e) => Update8DLabels();

    private void Update8DLabels()
    {
        if (EightDSpeedValText != null) EightDSpeedValText.Text = EightDSpeedSlider.Value.ToString("0.00", CultureInfo.InvariantCulture) + " Гц";
        if (EightDAmountValText != null) EightDAmountValText.Text = ((int)EightDAmountSlider.Value) + "%";
    }

    #endregion

    #region Crossfade

    private void CrossfadeEnableSwitch_Toggled(object sender, RoutedEventArgs e) { }

    private void CrossfadeDurationSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        UpdateCrossfadeLabel();
    }

    private void QuickCrossfade_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string s && int.TryParse(s, out int sec))
        {
            CrossfadeDurationSlider.Value = sec;
        }
    }

    private void UpdateCrossfadeLabel()
    {
        if (CrossfadeDurationText != null)
        {
            int sec = (int)Math.Round(CrossfadeDurationSlider.Value);
            CrossfadeDurationText.Text = $"{sec} сек";
        }
    }

    #endregion

    #region Master & Actions

    private void MasterEnableSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (Equalizer != null)
        {
            Equalizer.IsEnabled = MasterEnableSwitch.IsOn;
        }
    }

    private void ResetAllBtn_Click(object sender, RoutedEventArgs e)
    {
        // Reset Speed & Pitch
        _isSyncing = true;
        try
        {
            SpeedSlider.Value = 1.0;
            PitchSlider.Value = 0.0;
            SyncSpeedPitchSwitch.IsOn = false;
        }
        finally
        {
            _isSyncing = false;
        }
        UpdateSpeedPitchLabels();

        // Reset EQ
        Equalizer.ResetAll();
        PopulatePresetsList("Flat");

        // Reset Compressor
        CompEnableSwitch.IsOn = false;
        BassBoostSlider.Value = 0;
        TrebleBoostSlider.Value = 0;
        PunchSlider.Value = 0;
        CompThreshSlider.Value = -12;
        CompRatioSlider.Value = 4;
        CompAttackSlider.Value = 20;
        CompReleaseSlider.Value = 250;
        CompMakeupSlider.Value = 0;
        UpdateCompressorLabels();

        // Reset Limiter
        LimiterEnableSwitch.IsOn = false;
        LimiterCeilSlider.Value = -0.5;
        LimiterRelSlider.Value = 50;
        UpdateLimiterLabels();

        // Reset Reverb
        ReverbEnableSwitch.IsOn = false;
        ReverbRoomSlider.Value = 50;
        ReverbDampSlider.Value = 50;
        ReverbWetSlider.Value = 25;
        UpdateReverbLabels();

        // Reset 8D Audio
        EightDEnableSwitch.IsOn = false;
        EightDSpeedSlider.Value = 0.15;
        EightDAmountSlider.Value = 85;
        Update8DLabels();

        // Reset Loudness Normalization
        if (LoudnessNormEnableSwitch != null)
            LoudnessNormEnableSwitch.IsOn = false;

        // Reset Crossfade
        CrossfadeEnableSwitch.IsOn = true;
        CrossfadeDurationSlider.Value = 2;
        UpdateCrossfadeLabel();
    }

    private async void ApplyButton_Click(object sender, RoutedEventArgs e)
    {
        // 1. AUTO-SAVE to custom preset if one is currently selected!
        if (PresetComboBox.SelectedItem is ComboBoxItem item && item.Tag is string tag && tag != "Custom")
        {
            var customList = EqualizerControl.LoadCustomPresets();
            var existingCustom = customList.Find(p => p.Name.Equals(tag, StringComparison.OrdinalIgnoreCase));
            if (existingCustom != null)
            {
                // Auto-save updated slider values to current custom preset!
                Equalizer.SaveCurrentAsCustomPreset(existingCustom.Name);
                SettingsTable.SetSetting("Audio_Last_Preset", existingCustom.Name);
            }
            else
            {
                SettingsTable.SetSetting("Audio_Last_Preset", tag);
            }
        }
        else
        {
            SettingsTable.SetSetting("Audio_Last_Preset", "Custom");
        }

        SaveAllSettings();

        if (MasterEnableSwitch.IsOn)
        {
            var eq = Equalizer.getEqualizes();
            eq.IsEnabled = true;

            // Speed & Pitch
            eq.PlaybackSpeed = (float)SpeedSlider.Value;
            eq.PitchSemitones = (float)PitchSlider.Value;
            eq.LinkSpeedAndPitch = SyncSpeedPitchSwitch.IsOn;

            // Compressor
            eq.CompressorEnabled = CompEnableSwitch.IsOn;
            eq.CompressorAdvancedMode = _isAdvComp;
            eq.BassBoostGain = (float)BassBoostSlider.Value;
            eq.TrebleBoostGain = (float)TrebleBoostSlider.Value;
            eq.PunchAmount = (float)PunchSlider.Value;
            eq.CompThreshold = (float)CompThreshSlider.Value;
            eq.CompRatio = (float)CompRatioSlider.Value;
            eq.CompAttack = (float)CompAttackSlider.Value;
            eq.CompRelease = (float)CompReleaseSlider.Value;
            eq.CompMakeup = (float)CompMakeupSlider.Value;

            // Limiter
            eq.LimiterEnabled = LimiterEnableSwitch.IsOn;
            eq.LimiterCeiling = (float)LimiterCeilSlider.Value;
            eq.LimiterRelease = (float)LimiterRelSlider.Value;

            // Reverb
            eq.ReverbEnabled = ReverbEnableSwitch.IsOn;
            eq.ReverbRoomSize = (float)(ReverbRoomSlider.Value / 100.0);
            eq.ReverbDamping = (float)(ReverbDampSlider.Value / 100.0);
            float wet = (float)(ReverbWetSlider.Value / 100.0);
            eq.ReverbWet = wet;
            eq.ReverbDry = 1.0f - wet;

            // 8D Audio
            eq.EightDEnabled = EightDEnableSwitch.IsOn;
            eq.EightDSpeedHz = (float)EightDSpeedSlider.Value;
            eq.EightDAmount = (float)(EightDAmountSlider.Value / 100.0);

            // Loudness Normalization
            eq.LoudnessNormEnabled = LoudnessNormEnableSwitch != null && LoudnessNormEnableSwitch.IsOn;

            MediaPlayerService.Equalizer = eq;
            MediaPlayerService.ApplyPlaybackRate(1.0);
        }
        else
        {
            MediaPlayerService.Equalizer = null;
            MediaPlayerService.ApplyPlaybackRate(1.0);
        }

        // Reload track seamlessly with new equalizer filter applied
        await MediaPlayerService.ReloadCurrentTrackWithEqualizer();

        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private void CancelBtn_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke(this, EventArgs.Empty);
    private void CloseIconBtn_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke(this, EventArgs.Empty);

    #endregion
}
