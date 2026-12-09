using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace FavIconMaker
{
    /// <summary>
    /// ColorPickerControl.xaml 的交互逻辑
    /// </summary>
    public partial class ColorPickerControl : UserControl
    {
        public static readonly DependencyProperty SelectedColorProperty =
            DependencyProperty.Register(nameof(SelectedColor), typeof(Color), typeof(ColorPickerControl),
                new FrameworkPropertyMetadata(Colors.DodgerBlue, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnColorChanged));

        public Color SelectedColor
        {
            get => (Color)GetValue(SelectedColorProperty);
            set => SetValue(SelectedColorProperty, value);
        }

        private double _hue = 210, _sat = 1.0, _val = 0.85;
        private bool _draggingSv, _draggingHue, _updatingInternal;

        public ColorPickerControl()
        {
            InitializeComponent();
            SyncHsvFromColor(SelectedColor);
        }

        private static void OnColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is ColorPickerControl picker && !picker._updatingInternal)
                picker.SyncHsvFromColor((Color)e.NewValue);
        }

        private void SyncHsvFromColor(Color c)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            double delta = max - min;

            _val = max;
            _sat = max == 0 ? 0 : delta / max;
            if (delta != 0)
            {
                if (max == r) _hue = 60 * (((g - b) / delta) % 6);
                else if (max == g) _hue = 60 * (((b - r) / delta) + 2);
                else _hue = 60 * (((r - g) / delta) + 4);
                if (_hue < 0) _hue += 360;
            }
            HueBgRect.Fill = new SolidColorBrush(HsvToRgb(_hue, 1, 1));
            Canvas.SetLeft(HueThumb, (_hue / 360.0) * 204);
            Canvas.SetLeft(SvThumb, _sat * 208 - 6);
            Canvas.SetTop(SvThumb, (1 - _val) * 130 - 6);
        }

        private void UpdateColorFromHsv()
        {
            _updatingInternal = true;
            HueBgRect.Fill = new SolidColorBrush(HsvToRgb(_hue, 1, 1));
            SelectedColor = HsvToRgb(_hue, _sat, _val);
            _updatingInternal = false;
        }

        private void SvCanvas_MouseDown(object sender, MouseButtonEventArgs e) { _draggingSv = true; ((UIElement)sender).CaptureMouse(); UpdateSv(e.GetPosition((IInputElement)sender), (FrameworkElement)sender); }
        private void SvCanvas_MouseMove(object sender, MouseEventArgs e) { if (_draggingSv) UpdateSv(e.GetPosition((IInputElement)sender), (FrameworkElement)sender); }
        private void SvCanvas_MouseUp(object sender, MouseButtonEventArgs e) { _draggingSv = false; ((UIElement)sender).ReleaseMouseCapture(); }

        private void UpdateSv(Point p, FrameworkElement el)
        {
            _sat = Math.Clamp(p.X / el.ActualWidth, 0, 1);
            _val = 1.0 - Math.Clamp(p.Y / el.ActualHeight, 0, 1);
            Canvas.SetLeft(SvThumb, _sat * el.ActualWidth - 6);
            Canvas.SetTop(SvThumb, (1 - _val) * el.ActualHeight - 6);
            UpdateColorFromHsv();
        }

        private void HueBar_MouseDown(object sender, MouseButtonEventArgs e) { _draggingHue = true; ((UIElement)sender).CaptureMouse(); UpdateHue(e.GetPosition((IInputElement)sender), (FrameworkElement)sender); }
        private void HueBar_MouseMove(object sender, MouseEventArgs e) { if (_draggingHue) UpdateHue(e.GetPosition((IInputElement)sender), (FrameworkElement)sender); }
        private void HueBar_MouseUp(object sender, MouseButtonEventArgs e) { _draggingHue = false; ((UIElement)sender).ReleaseMouseCapture(); }

        private void UpdateHue(Point p, FrameworkElement el)
        {
            double ratio = Math.Clamp(p.X / el.ActualWidth, 0, 1);
            _hue = ratio * 360.0;
            Canvas.SetLeft(HueThumb, ratio * (el.ActualWidth - 6));
            UpdateColorFromHsv();
        }

        private void PresetColor_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Background is SolidColorBrush scb)
            {
                SelectedColor = scb.Color;
                DropToggle.IsChecked = false;
            }
        }

        private static Color HsvToRgb(double h, double s, double v)
        {
            int hi = Convert.ToInt32(Math.Floor(h / 60)) % 6;
            double f = h / 60 - Math.Floor(h / 60);
            byte vByte = (byte)(v * 255);
            byte p = (byte)(v * (1 - s) * 255);
            byte q = (byte)(v * (1 - f * s) * 255);
            byte t = (byte)(v * (1 - (1 - f) * s) * 255);

            return hi switch
            {
                0 => Color.FromRgb(vByte, t, p),
                1 => Color.FromRgb(q, vByte, p),
                2 => Color.FromRgb(p, vByte, t),
                3 => Color.FromRgb(p, q, vByte),
                4 => Color.FromRgb(t, p, vByte),
                _ => Color.FromRgb(vByte, p, q)
            };
        }
    }
}
