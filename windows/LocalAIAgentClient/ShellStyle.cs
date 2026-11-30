using Microsoft.Win32;
using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace LocalAIAgentClient
{
    // Visual language of the native shell: palette, control templates and vector icons.
    internal static class ShellStyle
    {
        internal const string MenuGlyph = "\uE712", MinimizeGlyph = "\uE921", MaximizeGlyph = "\uE922", RestoreGlyph = "\uE923";
        internal const string CloseGlyph = "\uE8BB", CloseTabGlyph = "\uE711", MoreTabsGlyph = "\uE70D", AddTabGlyph = "\uE710";
        internal const string IconFont = "Segoe Fluent Icons, Segoe MDL2 Assets";
        internal const string TextFont = "Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI, Microsoft YaHei";

        internal sealed class Palette
        {
            internal Color Surface, Chrome, Paper, Text, Sub, Line, Accent, AccentText, Tint, Hover, Pressed, SegTrack, SegOn, WarnBg, WarnText, Log;
        }

        private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

        internal static readonly Palette Light = new Palette {
            Surface = C("#F8F9FA"), Chrome = C("#F1F3F4"), Paper = C("#FFFFFF"), Text = C("#182329"), Sub = C("#536069"), Line = C("#D4DADD"),
            Accent = C("#1C6456"), AccentText = C("#FFFFFF"), Tint = C("#E2EFEB"), Hover = C("#14000000"), Pressed = C("#22000000"),
            SegTrack = C("#10000000"), SegOn = C("#FFFFFF"), WarnBg = C("#FFF4CE"), WarnText = C("#4A3B00"), Log = C("#F1F3F4")
        };
        internal static readonly Palette Dark = new Palette {
            Surface = C("#191E22"), Chrome = C("#20262B"), Paper = C("#252C31"), Text = C("#EFF3F4"), Sub = C("#B2BFC5"), Line = C("#40494D"),
            Accent = C("#99D7C5"), AccentText = C("#0F2A23"), Tint = C("#30453F"), Hover = C("#1FFFFFFF"), Pressed = C("#2EFFFFFF"),
            SegTrack = C("#16FFFFFF"), SegOn = C("#2EFFFFFF"), WarnBg = C("#43361A"), WarnText = C("#FCE9B0"), Log = C("#1B2024")
        };

        internal static bool SystemDark()
        {
            try {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
            } catch { return false; }
        }

        internal static bool IsDark(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) < 140;

        internal static void Apply(ResourceDictionary resources, Palette p, Color chrome, Color surface)
        {
            void Set(string key, Color color) {
                if (resources[key] is SolidColorBrush brush && !brush.IsFrozen) brush.Color = color;
                else resources[key] = new SolidColorBrush(color);
            }
            Set("Surface", surface); Set("Chrome", chrome); Set("Paper", p.Paper); Set("Text", p.Text); Set("Sub", p.Sub);
            Set("Line", p.Line); Set("Accent", p.Accent); Set("AccentText", p.AccentText); Set("Tint", p.Tint);
            Set("Hover", p.Hover); Set("Pressed", p.Pressed); Set("SegTrack", p.SegTrack); Set("SegOn", p.SegOn);
            Set("WarnBg", p.WarnBg); Set("WarnText", p.WarnText); Set("Log", p.Log);
        }

        internal static ResourceDictionary Styles()
        {
            var xaml = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<Style x:Key='Ring'><Setter Property='Control.Template'><Setter.Value><ControlTemplate>
  <Rectangle Margin='-3' Stroke='#3C9C86' StrokeThickness='2' RadiusX='7' RadiusY='7' SnapsToDevicePixels='True'/>
</ControlTemplate></Setter.Value></Setter></Style>

<Style x:Key='Caption' TargetType='Button'>
  <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Background' Value='Transparent'/>
  <Setter Property='Width' Value='46'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
    <Border x:Name='Box' Background='{TemplateBinding Background}'>
      <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.Foreground='{TemplateBinding Foreground}'/>
    </Border>
    <ControlTemplate.Triggers>
      <Trigger Property='Tag' Value='native-hover'><Setter TargetName='Box' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
      <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
      <Trigger Property='Tag' Value='native-pressed'><Setter TargetName='Box' Property='Background' Value='{DynamicResource Pressed}'/></Trigger>
      <Trigger Property='IsPressed' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource Pressed}'/></Trigger>
    </ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
</Style>
<Style x:Key='CaptionClose' TargetType='Button' BasedOn='{StaticResource Caption}'>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
    <Border x:Name='Box' Background='Transparent'>
      <ContentPresenter x:Name='Glyph' HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.Foreground='{TemplateBinding Foreground}'/>
    </Border>
    <ControlTemplate.Triggers>
      <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='Background' Value='#C42B1C'/><Setter TargetName='Glyph' Property='TextElement.Foreground' Value='White'/></Trigger>
      <Trigger Property='IsPressed' Value='True'><Setter TargetName='Box' Property='Background' Value='#B02A1A'/><Setter TargetName='Glyph' Property='TextElement.Foreground' Value='White'/></Trigger>
    </ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
</Style>

<Style x:Key='Tool' TargetType='Button'>
  <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Background' Value='Transparent'/>
  <Setter Property='Width' Value='32'/><Setter Property='Height' Value='32'/><Setter Property='FocusVisualStyle' Value='{StaticResource Ring}'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
    <Border x:Name='Box' CornerRadius='6' Background='{TemplateBinding Background}'>
      <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.Foreground='{TemplateBinding Foreground}'/>
    </Border>
    <ControlTemplate.Triggers>
      <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
      <Trigger Property='IsPressed' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource Pressed}'/></Trigger>
    </ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
</Style>

<Style x:Key='Segment' TargetType='Button'>
  <Setter Property='Foreground' Value='{DynamicResource Sub}'/><Setter Property='Background' Value='Transparent'/><Setter Property='Tag' Value='off'/>
  <Setter Property='Height' Value='26'/><Setter Property='FocusVisualStyle' Value='{StaticResource Ring}'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
    <Border x:Name='Box' CornerRadius='5' Background='{TemplateBinding Background}' Padding='13,0'>
      <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.Foreground='{TemplateBinding Foreground}'/>
    </Border>
    <ControlTemplate.Triggers>
      <MultiTrigger><MultiTrigger.Conditions><Condition Property='IsMouseOver' Value='True'/><Condition Property='Tag' Value='off'/></MultiTrigger.Conditions>
        <Setter TargetName='Box' Property='Background' Value='{DynamicResource Hover}'/></MultiTrigger>
      <Trigger Property='Tag' Value='on'><Setter TargetName='Box' Property='Background' Value='{DynamicResource SegOn}'/><Setter Property='Foreground' Value='{DynamicResource Text}'/></Trigger>
    </ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
</Style>

<Style x:Key='TabLabel' TargetType='Button'>
  <Setter Property='Foreground' Value='{DynamicResource Sub}'/><Setter Property='Background' Value='Transparent'/><Setter Property='Tag' Value='off'/>
  <Setter Property='Height' Value='28'/><Setter Property='FocusVisualStyle' Value='{StaticResource Ring}'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
    <Border x:Name='Box' CornerRadius='6,0,0,6' Background='{TemplateBinding Background}' Padding='11,0,6,0'>
      <ContentPresenter HorizontalAlignment='Left' VerticalAlignment='Center' TextElement.Foreground='{TemplateBinding Foreground}'/>
    </Border>
    <ControlTemplate.Triggers>
      <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
      <Trigger Property='Tag' Value='on'><Setter TargetName='Box' Property='Background' Value='{DynamicResource SegOn}'/><Setter Property='Foreground' Value='{DynamicResource Text}'/></Trigger>
    </ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
</Style>
<Style x:Key='TabClose' TargetType='Button'>
  <Setter Property='Foreground' Value='{DynamicResource Sub}'/><Setter Property='Background' Value='Transparent'/><Setter Property='Tag' Value='off'/>
  <Setter Property='Width' Value='26'/><Setter Property='Height' Value='28'/><Setter Property='FocusVisualStyle' Value='{StaticResource Ring}'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
    <Border x:Name='Box' CornerRadius='0,6,6,0' Background='{TemplateBinding Background}'>
      <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.Foreground='{TemplateBinding Foreground}'/>
    </Border>
    <ControlTemplate.Triggers>
      <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource Hover}'/><Setter Property='Foreground' Value='{DynamicResource Text}'/></Trigger>
      <Trigger Property='Tag' Value='on'><Setter TargetName='Box' Property='Background' Value='{DynamicResource SegOn}'/></Trigger>
      <MultiTrigger><MultiTrigger.Conditions><Condition Property='IsMouseOver' Value='True'/><Condition Property='Tag' Value='on'/></MultiTrigger.Conditions>
        <Setter TargetName='Box' Property='Background' Value='{DynamicResource Pressed}'/></MultiTrigger>
    </ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
</Style>

<Style x:Key='Primary' TargetType='Button'>
  <Setter Property='Foreground' Value='{DynamicResource AccentText}'/><Setter Property='Background' Value='{DynamicResource Accent}'/>
  <Setter Property='MinHeight' Value='36'/><Setter Property='MinWidth' Value='96'/><Setter Property='FocusVisualStyle' Value='{StaticResource Ring}'/><Setter Property='Cursor' Value='Hand'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
    <Border x:Name='Box' CornerRadius='7' Background='{TemplateBinding Background}' Padding='18,0'>
      <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.Foreground='{TemplateBinding Foreground}' TextElement.FontWeight='SemiBold'/>
    </Border>
    <ControlTemplate.Triggers>
      <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='Opacity' Value='0.9'/></Trigger>
      <Trigger Property='IsPressed' Value='True'><Setter TargetName='Box' Property='Opacity' Value='0.78'/></Trigger>
    </ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
</Style>
<Style x:Key='Secondary' TargetType='Button'>
  <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Background' Value='{DynamicResource Paper}'/>
  <Setter Property='MinHeight' Value='36'/><Setter Property='MinWidth' Value='96'/><Setter Property='FocusVisualStyle' Value='{StaticResource Ring}'/><Setter Property='Cursor' Value='Hand'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
    <Border x:Name='Box' CornerRadius='7' Background='{TemplateBinding Background}' BorderBrush='{DynamicResource Line}' BorderThickness='1' Padding='17,0'>
      <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.Foreground='{TemplateBinding Foreground}'/>
    </Border>
    <ControlTemplate.Triggers>
      <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger>
      <Trigger Property='IsPressed' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource Pressed}'/></Trigger>
    </ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
</Style>

<Style x:Key='Choice' TargetType='Button'>
  <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Background' Value='Transparent'/>
  <Setter Property='HorizontalContentAlignment' Value='Stretch'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Cursor' Value='Hand'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
    <Border x:Name='Box' Background='{TemplateBinding Background}' Padding='18,16'>
      <ContentPresenter TextElement.Foreground='{TemplateBinding Foreground}'/>
    </Border>
    <ControlTemplate.Triggers>
      <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
      <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
      <Trigger Property='IsPressed' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource Pressed}'/></Trigger>
    </ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
</Style>

<Style TargetType='ContextMenu'>
  <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='HasDropShadow' Value='True'/><Setter Property='FontFamily' Value='" + TextFont + @"'/><Setter Property='FontSize' Value='13'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContextMenu'>
    <Border Margin='8' Background='{DynamicResource Paper}' BorderBrush='{DynamicResource Line}' BorderThickness='1' CornerRadius='8' Padding='4' SnapsToDevicePixels='True'>
      <Border.Effect><DropShadowEffect BlurRadius='14' ShadowDepth='3' Direction='270' Opacity='0.28'/></Border.Effect>
      <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>
    </Border>
  </ControlTemplate></Setter.Value></Setter>
</Style>
<Style TargetType='MenuItem'>
  <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='MinWidth' Value='210'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'>
    <Border x:Name='Box' CornerRadius='5' Background='Transparent' Padding='10,7' Margin='0,1'>
      <Grid><Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
        <ContentPresenter ContentSource='Header' RecognizesAccessKey='True' VerticalAlignment='Center'/>
        <TextBlock Grid.Column='1' Text='{TemplateBinding InputGestureText}' Margin='28,0,0,0' Foreground='{DynamicResource Sub}' FontSize='12' VerticalAlignment='Center'/>
      </Grid>
    </Border>
    <ControlTemplate.Triggers>
      <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
    </ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
</Style>

<Style TargetType='TextBox'>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'>
    <Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='8' Padding='{TemplateBinding Padding}'>
      <ScrollViewer x:Name='PART_ContentHost' Focusable='False' HorizontalScrollBarVisibility='Hidden' VerticalScrollBarVisibility='{TemplateBinding VerticalScrollBarVisibility}'/>
    </Border>
  </ControlTemplate></Setter.Value></Setter>
</Style>

<Style TargetType='ScrollBar'>
  <Setter Property='Width' Value='10'/><Setter Property='Background' Value='Transparent'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
    <Track x:Name='PART_Track' IsDirectionReversed='True' Margin='2'>
      <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' IsTabStop='False' Focusable='False'/></Track.DecreaseRepeatButton>
      <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' IsTabStop='False' Focusable='False'/></Track.IncreaseRepeatButton>
      <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border CornerRadius='3' Background='{DynamicResource Line}'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
    </Track>
  </ControlTemplate></Setter.Value></Setter>
  <Style.Triggers><Trigger Property='Orientation' Value='Horizontal'><Setter Property='Height' Value='10'/><Setter Property='Width' Value='Auto'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Border/></ControlTemplate></Setter.Value></Setter></Trigger></Style.Triggers>
</Style>
</ResourceDictionary>";
            return (ResourceDictionary)XamlReader.Parse(xaml);
        }

        // 24x24 stroke icons. Rectangles use the second string as "x,y,w,h,r;..." and paths the first.
        private static readonly string[][] Glyphs = {
            new[] { "monitor", "M12 17v3.5M7.5 20.5h9", "2.5,4,19,13,2.5" },
            new[] { "network", "M12 8v4M5.5 16v-4h13v4", "8.5,2.5,7,5.5,1.4;2,16,7,5.5,1.4;15,16,7,5.5,1.4" },
            new[] { "arrow", "M9 5l7 7-7 7", "" },
            new[] { "download", "M12 3.5v11M7 10l5 5 5-5M4.5 19.5h15", "" },
            new[] { "alert", "M12 7.5v5.5M12 16.7v.1", "" },
            new[] { "power", "M12 3.5v8M6.6 6.8a7.5 7.5 0 1 0 10.8 0", "" },
            new[] { "refresh", "M20 5v5h-5M4 19v-5h5M18.4 9.5A7 7 0 0 0 5.8 8M5.6 14.5A7 7 0 0 0 18.2 16", "" }
        };

        internal static FrameworkElement Icon(string name, double size, string brushKey)
        {
            var canvas = new Canvas { Width = 24, Height = 24 };
            foreach (var g in Glyphs) {
                if (g[0] != name) continue;
                void Add(Geometry geometry) {
                    var path = new System.Windows.Shapes.Path { Data = geometry, StrokeThickness = 1.65, StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
                    path.SetResourceReference(Shape.StrokeProperty, brushKey);
                    canvas.Children.Add(path);
                }
                if (name == "alert") Add(new EllipseGeometry(new Point(12, 12), 9, 9));
                if (g[1].Length > 0) Add(Geometry.Parse(g[1]));
                foreach (var spec in g[2].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)) {
                    var n = Array.ConvertAll(spec.Split(','), s => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture));
                    Add(new RectangleGeometry(new Rect(n[0], n[1], n[2], n[3]), n[4], n[4]));
                }
            }
            return new Viewbox { Width = size, Height = size, Child = canvas };
        }

        internal static ImageSource Logo()
        {
            try {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico")) {
                    var frames = new IconBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
                    BitmapFrame best = null;
                    foreach (var frame in frames) if (best == null || frame.PixelWidth > best.PixelWidth) best = frame;
                    best?.Freeze();
                    return best;
                }
            } catch (Exception ex) when (ex is IOException || ex is NotSupportedException || ex is ArgumentException) { return null; }
        }
    }
}
