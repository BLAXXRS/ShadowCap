using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ShadowCap
{
    public static class Theme
    {
        public static readonly SolidColorBrush BgWindow = BrushFromHex("#EB0D0F14");
        public static readonly SolidColorBrush BgSolid = BrushFromHex("#FF0D0F14");
        public static readonly SolidColorBrush BgCard = BrushFromHex("#FF161A22");
        public static readonly SolidColorBrush BgCardAlt = BrushFromHex("#FF1C212C");
        public static readonly SolidColorBrush BgInput = BrushFromHex("#FF11141B");
        public static readonly SolidColorBrush BorderSubtle = BrushFromHex("#FF262D3B");
        public static readonly SolidColorBrush BorderBright = BrushFromHex("#FF374151");

        public static readonly SolidColorBrush NvGreen = BrushFromHex("#FF76B900");
        public static readonly SolidColorBrush NvGreenBright = BrushFromHex("#FF8EE000");
        public static readonly SolidColorBrush NvGreenDim = BrushFromHex("#3376B900");

        public static readonly SolidColorBrush RecRed = BrushFromHex("#FFEF4444");
        public static readonly SolidColorBrush RecRedDim = BrushFromHex("#33EF4444");
        public static readonly SolidColorBrush ShotBlue = BrushFromHex("#FF38BDF8");
        public static readonly SolidColorBrush AmberWarn = BrushFromHex("#FFF59E0B");

        public static readonly SolidColorBrush TextPrimary = BrushFromHex("#FFF3F4F6");
        public static readonly SolidColorBrush TextSecondary = BrushFromHex("#FF9CA3AF");
        public static readonly SolidColorBrush TextMuted = BrushFromHex("#FF6B7280");

        public static readonly FontFamily UiFont = new FontFamily("Segoe UI");

        public static SolidColorBrush BrushFromHex(string hex)
        {
            SolidColorBrush b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        public static TextBlock MakeLabel(string text, double size, FontWeight weight, Brush brush)
        {
            return new TextBlock
            {
                Text = text,
                FontFamily = UiFont,
                FontSize = size,
                FontWeight = weight,
                Foreground = brush,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        public static Border MakeCard(UIElement child, Thickness? padding = null)
        {
            return new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = padding ?? new Thickness(14),
                Child = child
            };
        }

        public static Button MakePillButton(string text, Brush bg, Brush fg, double fontSize = 12, Thickness? padding = null)
        {
            Button btn = new Button
            {
                Content = text,
                FontFamily = UiFont,
                FontSize = fontSize,
                FontWeight = FontWeights.SemiBold,
                Foreground = fg,
                Background = bg,
                BorderThickness = new Thickness(0),
                Padding = padding ?? new Thickness(14, 7, 14, 7),
                Cursor = Cursors.Hand
            };

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "bd";
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(cp);
            tpl.VisualTree = border;

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.88));
            tpl.Triggers.Add(hover);

            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45));
            tpl.Triggers.Add(disabled);

            btn.Template = tpl;
            return btn;
        }

        public static CheckBox MakeToggleSwitch(bool initial, Action<bool> onChanged)
        {
            CheckBox cb = new CheckBox
            {
                IsChecked = initial,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };

            ControlTemplate tpl = new ControlTemplate(typeof(CheckBox));
            FrameworkElementFactory track = new FrameworkElementFactory(typeof(Border));
            track.Name = "track";
            track.SetValue(FrameworkElement.WidthProperty, 40.0);
            track.SetValue(FrameworkElement.HeightProperty, 22.0);
            track.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
            track.SetValue(Border.BackgroundProperty, BrushFromHex("#FF2A3140"));
            track.SetValue(Border.BorderBrushProperty, BorderBright);
            track.SetValue(Border.BorderThicknessProperty, new Thickness(1));

            FrameworkElementFactory grid = new FrameworkElementFactory(typeof(Grid));
            FrameworkElementFactory thumb = new FrameworkElementFactory(typeof(Ellipse));
            thumb.Name = "thumb";
            thumb.SetValue(FrameworkElement.WidthProperty, 16.0);
            thumb.SetValue(FrameworkElement.HeightProperty, 16.0);
            thumb.SetValue(Shape.FillProperty, Brushes.White);
            thumb.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            thumb.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            thumb.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 0, 2, 0));

            grid.AppendChild(thumb);
            track.AppendChild(grid);
            tpl.VisualTree = track;

            Trigger checkedTrig = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            checkedTrig.Setters.Add(new Setter(Border.BackgroundProperty, NvGreen, "track"));
            checkedTrig.Setters.Add(new Setter(Border.BorderBrushProperty, NvGreenBright, "track"));
            checkedTrig.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right, "thumb"));
            tpl.Triggers.Add(checkedTrig);

            cb.Template = tpl;
            cb.Checked += delegate { if (onChanged != null) onChanged(true); };
            cb.Unchecked += delegate { if (onChanged != null) onChanged(false); };
            return cb;
        }

        private static ControlTemplate _darkComboTemplate;
        private static Style _darkComboItemStyle;

        public static ComboBox MakeComboBox()
        {
            if (_darkComboTemplate == null)
            {
                string tplXaml =
@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                   xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                   TargetType='ComboBox'>
    <Grid>
        <ToggleButton Name='ToggleButton'
                      Focusable='False'
                      IsChecked='{Binding Path=IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'
                      ClickMode='Press'>
            <ToggleButton.Template>
                <ControlTemplate TargetType='ToggleButton'>
                    <Border Name='Border'
                            Background='#FF11141B'
                            BorderBrush='#FF374151'
                            BorderThickness='1'
                            CornerRadius='6'>
                        <Grid>
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width='*'/>
                                <ColumnDefinition Width='24'/>
                            </Grid.ColumnDefinitions>
                            <Path Grid.Column='1'
                                  HorizontalAlignment='Center'
                                  VerticalAlignment='Center'
                                  Fill='#FF9CA3AF'
                                  Data='M 0 0 L 4.5 5 L 9 0 Z'/>
                        </Grid>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='Border' Property='Background' Value='#FF1C212C'/>
                            <Setter TargetName='Border' Property='BorderBrush' Value='#FF76B900'/>
                        </Trigger>
                        <Trigger Property='IsChecked' Value='True'>
                            <Setter TargetName='Border' Property='BorderBrush' Value='#FF76B900'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </ToggleButton.Template>
        </ToggleButton>
        <ContentPresenter Name='ContentSite'
                          IsHitTestVisible='False'
                          Content='{TemplateBinding SelectionBoxItem}'
                          ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'
                          ContentTemplateSelector='{TemplateBinding ItemTemplateSelector}'
                          Margin='10,4,28,4'
                          VerticalAlignment='Center'
                          HorizontalAlignment='Left'/>
        <Popup Name='Popup'
               Placement='Bottom'
               IsOpen='{TemplateBinding IsDropDownOpen}'
               AllowsTransparency='True'
               Focusable='False'
               PopupAnimation='Slide'>
            <Grid Name='DropDown'
                  SnapsToDevicePixels='True'
                  MinWidth='{TemplateBinding ActualWidth}'
                  MaxHeight='{TemplateBinding MaxDropDownHeight}'>
                <Border Name='DropDownBorder'
                        Background='#FF161A22'
                        BorderBrush='#FF374151'
                        BorderThickness='1'
                        CornerRadius='6'
                        Margin='0,3,0,0'>
                    <ScrollViewer Margin='2' SnapsToDevicePixels='True' VerticalScrollBarVisibility='Auto'>
                        <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Contained'/>
                    </ScrollViewer>
                </Border>
            </Grid>
        </Popup>
    </Grid>
</ControlTemplate>";
                _darkComboTemplate = (ControlTemplate)XamlReader.Parse(tplXaml);
            }

            if (_darkComboItemStyle == null)
            {
                string itemXaml =
@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
         xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
         TargetType='ComboBoxItem'>
    <Setter Property='Foreground' Value='#FFF3F4F6'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Padding' Value='10,6,10,6'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'>
        <Setter.Value>
            <ControlTemplate TargetType='ComboBoxItem'>
                <Border Name='Bd'
                        Background='{TemplateBinding Background}'
                        CornerRadius='4'
                        Padding='{TemplateBinding Padding}'>
                    <ContentPresenter VerticalAlignment='Center'/>
                </Border>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsHighlighted' Value='True'>
                        <Setter TargetName='Bd' Property='Background' Value='#FF232A38'/>
                    </Trigger>
                    <Trigger Property='IsSelected' Value='True'>
                        <Setter TargetName='Bd' Property='Background' Value='#3376B900'/>
                        <Setter Property='Foreground' Value='#FF8EE000'/>
                    </Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>
        </Setter.Value>
    </Setter>
</Style>";
                _darkComboItemStyle = (Style)XamlReader.Parse(itemXaml);
            }

            ComboBox cb = new ComboBox
            {
                FontFamily = UiFont,
                FontSize = 12.5,
                Foreground = TextPrimary,
                Background = BgInput,
                BorderBrush = BorderBright,
                BorderThickness = new Thickness(1),
                Height = 32,
                Template = _darkComboTemplate,
                ItemContainerStyle = _darkComboItemStyle
            };
            return cb;
        }

        public static Slider MakeSlider(double min, double max, double val, double tick = 1)
        {
            return new Slider
            {
                Minimum = min,
                Maximum = max,
                Value = val,
                TickFrequency = tick,
                IsSnapToTickEnabled = true,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = NvGreen
            };
        }
    }
}
