using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Newtonsoft.Json.Linq;

namespace RawAccelModern
{
    public partial class MainWindow
    {
        private sealed class CurveEditor
        {
            internal readonly StackPanel Panel = new StackPanel();
            internal readonly CheckBox Gain = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
            internal readonly Dictionary<CurveParameter, TextBox> Fields = new Dictionary<CurveParameter, TextBox>();
            internal readonly string Title;
            internal readonly string Description;

            internal CurveEditor(string title, string description)
            {
                Title = title;
                Description = description;
            }
        }

        private readonly Dictionary<string, CurveEditor> additionalCurveEditors =
            new Dictionary<string, CurveEditor>(StringComparer.OrdinalIgnoreCase);
        private readonly ComboBox powerCapMode = new ComboBox { Height = 38 };
        private bool loadingCurveEditors;

        private void InitializeAdditionalCurveEditors()
        {
            AddCurveEditor("jump", "Jump Curve Parameters", "Change sensitivity around a chosen input speed.");
            AddCurveEditor("synchronous", "Synchronous Curve Parameters", "Transition from low to high sensitivity around the sync speed.");
            AddCurveEditor("power", "Power Curve Parameters", "Shape sensitivity with a power law and an optional cap.");
        }

        private void AddCurveEditor(string mode, string title, string description)
        {
            CurveEditor editor = new CurveEditor(title, description);
            additionalCurveEditors.Add(mode, editor);
            editor.Panel.Visibility = Visibility.Collapsed;
            AdditionalCurveFields.Children.Add(editor.Panel);
            editor.Gain.Click += delegate { MarkCurvePendingAndRedraw(); };
            AddCurveField(editor.Panel, "Gain", editor.Gain, 65);
            if (mode == "power")
            {
                powerCapMode.Items.Add(new ComboBoxItem { Content = "Input & Output", Tag = "in_out" });
                powerCapMode.Items.Add(new ComboBoxItem { Content = "Input", Tag = "input" });
                powerCapMode.Items.Add(new ComboBoxItem { Content = "Output", Tag = "output" });
                powerCapMode.SelectionChanged += delegate
                {
                    if (!loadingCurveEditors && IsLoaded && settings != null) MarkCurvePendingAndRedraw();
                };
                AddCurveField(editor.Panel, "Power Cap Mode", powerCapMode, 145);
            }
            foreach (CurveParameter parameter in CurveMath.GetModeParameters(mode))
            {
                TextBox box = new TextBox { Tag = parameter };
                editor.Fields.Add(parameter, box);
                AddCurveField(editor.Panel, parameter.Label, box, 105);
            }
        }

        private void AddCurveField(Panel panel, string label, Control input, double width)
        {
            Grid row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
            row.Children.Add(new TextBlock { Text = label, Style = (Style)FindResource("FieldLabel"), TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 32, 0) });
            row.Children.Add(new Button { Tag = label, Style = (Style)FindResource("InfoButton"), HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 0, 8, 0) });
            Grid.SetColumn(input, 1);
            row.Children.Add(input);
            panel.Children.Add(row);
        }

        private bool ShowAdditionalCurveEditor(string mode)
        {
            CurveEditor selected;
            bool found = additionalCurveEditors.TryGetValue(mode, out selected);
            AdditionalCurveCard.Visibility = found ? Visibility.Visible : Visibility.Collapsed;
            foreach (CurveEditor editor in additionalCurveEditors.Values)
                editor.Panel.Visibility = editor == selected ? Visibility.Visible : Visibility.Collapsed;
            if (!found) return false;
            AdditionalCurveTitle.Text = T(selected.Title);
            AdditionalCurveDescription.Text = T(selected.Description);
            foreach (Grid row in selected.Panel.Children)
            {
                Button help = (Button)row.Children[1];
                Control input = (Control)row.Children[2];
                string label = (string)help.Tag;
                AutomationProperties.SetName(input, T(label));
                help.ToolTip = input.ToolTip = Localization.GetHelpText(label, currentLanguage);
            }
            return true;
        }

        private void LoadAdditionalCurveValues(JObject accel, string savedMode)
        {
            JObject cap = accel == null ? null : accel["Cap / Jump"] as JObject;
            loadingCurveEditors = true;
            try
            {
                foreach (KeyValuePair<string, CurveEditor> entry in additionalCurveEditors)
                {
                    entry.Value.Gain.IsChecked = accel == null || accel["Gain / Velocity"] == null || accel["Gain / Velocity"].Value<bool>();
                    foreach (KeyValuePair<CurveParameter, TextBox> field in entry.Value.Fields)
                    {
                        CurveParameter parameter = field.Key;
                        double value = GetDouble(parameter.IsCap ? cap : accel, parameter.Key, parameter.DefaultValue);
                        // Zero disables a Power/Classic cap, but Jump requires a positive threshold and multiplier.
                        if (entry.Key == "jump" && !String.Equals(savedMode, "jump", StringComparison.OrdinalIgnoreCase)
                            && parameter.IsCap && value == 0)
                            value = parameter.DefaultValue;
                        field.Value.Text = value.ToString("R", CultureInfo.InvariantCulture);
                    }
                }
                SelectCapMode(powerCapMode, accel == null ? null : (string)accel["Cap mode"]);
            }
            finally { loadingCurveEditors = false; }
        }

        private void WriteAdditionalCurveValues(JObject accel, string mode)
        {
            CurveEditor editor;
            if (!additionalCurveEditors.TryGetValue(mode, out editor)) return;
            JObject cap = accel["Cap / Jump"] as JObject ?? new JObject();
            accel["Gain / Velocity"] = editor.Gain.IsChecked == true;
            foreach (KeyValuePair<CurveParameter, TextBox> field in editor.Fields)
            {
                CurveParameter parameter = field.Key;
                double value = ReadNumber(field.Value, parameter.Label);
                if (!parameter.IsValid(value))
                    throw new InvalidDataException(String.Format(T("Invalid value in {0}."), T(parameter.Label)) + " "
                        + Localization.GetHelpText(parameter.Label, currentLanguage));
                (parameter.IsCap ? cap : accel)[parameter.Key] = value;
            }
            if (mode == "power")
            {
                string capMode = SelectedCapMode(powerCapMode);
                if (!CurveMath.IsPowerCapValid(capMode, (double)cap["x"], (double)cap["y"], (double)accel["outputOffset"]))
                    throw new InvalidDataException(T("A combined Power cap needs two positive values. An enabled output cap cannot be below the output offset."));
                accel["Cap mode"] = capMode;
            }
            if (mode == "jump" || mode == "power") accel["Cap / Jump"] = cap;
        }
    }
}
