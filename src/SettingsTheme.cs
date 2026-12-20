using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace CommandRing
{
    internal sealed class SettingsTheme
    {
        internal const string Graphite = "graphite", Lilac = "lilac", Cyberpunk = "cyberpunk",
            Emerald = "emerald", Amber = "amber";
        readonly Dictionary<string, Brush> colors = new Dictionary<string, Brush>(StringComparer.Ordinal);

        static readonly SettingsTheme Dark = new SettingsTheme(new Dictionary<string, string>
        {
            ["Back"] = "#0F141D", ["Panel"] = "#17212D", ["Line"] = "#394B60",
            ["Ink"] = "#F3F7FC", ["Muted"] = "#B1BED1", ["Quiet"] = "#98AAC0",
            ["Accent"] = "#98DAFF", ["Warn"] = "#FFD099", ["ActiveBack"] = "#1C3B50",
            ["Field"] = "#111925", ["Button"] = "#202F40", ["Primary"] = "#98DAFF",
            ["PrimaryBorder"] = "#BDE9FF", ["PrimaryInk"] = "#112431", ["HoverBorder"] = "#698AA5",
            ["ScrollTrack"] = "#141D29", ["ScrollGrip"] = "#5B7895", ["ScrollHover"] = "#8BABCA",
            ["Selection"] = "#28577A", ["OptionBack"] = "#293E54", ["PopupBack"] = "#172433",
            ["PopupLine"] = "#587392", ["RingBack"] = "#101820", ["RingSector"] = "#202D3B",
            ["RingCore"] = "#182430", ["RingHover"] = "#315067", ["RingPick"] = "#184A64",
            ["RingOnPick"] = "#F4FAFF", ["RingBorder"] = "#536D86", ["RingDim"] = "#AFC0D0",
            ["RingDisabled"] = "#B1BED1",
        });

        static readonly SettingsTheme Light = new SettingsTheme(new Dictionary<string, string>
        {
            ["Back"] = "#F4F2F9", ["Panel"] = "#FFFEFF", ["Line"] = "#A497BC",
            ["Ink"] = "#241D35", ["Muted"] = "#514563", ["Quiet"] = "#685578",
            ["Accent"] = "#613AA4", ["Warn"] = "#85400F", ["ActiveBack"] = "#EBE1F7",
            ["Field"] = "#F7F4FC", ["Button"] = "#F0EAF8", ["Primary"] = "#613AA4",
            ["PrimaryBorder"] = "#4B287F", ["PrimaryInk"] = "#FFFFFF", ["HoverBorder"] = "#8064A6",
            ["ScrollTrack"] = "#E9E2F3", ["ScrollGrip"] = "#88739F", ["ScrollHover"] = "#654A85",
            ["Selection"] = "#DDCBF2", ["OptionBack"] = "#EDE2F8", ["PopupBack"] = "#FBF8FF",
            ["PopupLine"] = "#88729E", ["RingBack"] = "#E9E1F3", ["RingSector"] = "#FFFDFE",
            ["RingCore"] = "#F7EFFC", ["RingHover"] = "#ECE1F7", ["RingPick"] = "#613AA4",
            ["RingOnPick"] = "#FFF8FF", ["RingBorder"] = "#9680B0", ["RingDim"] = "#554367",
            ["RingDisabled"] = "#6E5F80",
        });

        static readonly SettingsTheme CyberpunkPalette = new SettingsTheme(new Dictionary<string, string>
        {
            ["Back"] = "#10151B", ["Panel"] = "#151F28", ["Line"] = "#507E89",
            ["Ink"] = "#F6F8F3", ["Muted"] = "#C3D7DC", ["Quiet"] = "#ACC2CB",
            ["Accent"] = "#FFE964", ["Warn"] = "#FFB2CD", ["ActiveBack"] = "#393516",
            ["Field"] = "#111C24", ["Button"] = "#192F37", ["Primary"] = "#FFE654",
            ["PrimaryBorder"] = "#FFF28F", ["PrimaryInk"] = "#24200D", ["HoverBorder"] = "#71E5F0",
            ["ScrollTrack"] = "#15272E", ["ScrollGrip"] = "#5FA6AA", ["ScrollHover"] = "#82E5E9",
            ["Selection"] = "#3B5773", ["OptionBack"] = "#203944", ["PopupBack"] = "#172932",
            ["PopupLine"] = "#61A6AC", ["RingBack"] = "#101820", ["RingSector"] = "#1C2A34",
            ["RingCore"] = "#151E25", ["RingHover"] = "#274655", ["RingPick"] = "#F9DE48",
            ["RingOnPick"] = "#211D0C", ["RingBorder"] = "#72DBE2", ["RingDim"] = "#8CE1E6",
            ["RingDisabled"] = "#BDD0D9",
        });

        static readonly SettingsTheme EmeraldPalette = new SettingsTheme(new Dictionary<string, string>
        {
            ["Back"] = "#0D1917", ["Panel"] = "#162723", ["Line"] = "#5B8878",
            ["Ink"] = "#EFFAF5", ["Muted"] = "#BBDBD0", ["Quiet"] = "#A5C5B9",
            ["Accent"] = "#87F2BE", ["Warn"] = "#F8CAA0", ["ActiveBack"] = "#1F473B",
            ["Field"] = "#11241E", ["Button"] = "#203C33", ["Primary"] = "#87F2BE",
            ["PrimaryBorder"] = "#A5F9CF", ["PrimaryInk"] = "#0D3024", ["HoverBorder"] = "#81B49E",
            ["ScrollTrack"] = "#162C24", ["ScrollGrip"] = "#5D9984", ["ScrollHover"] = "#89D4B5",
            ["Selection"] = "#285D4A", ["OptionBack"] = "#21463A", ["PopupBack"] = "#17312A",
            ["PopupLine"] = "#669A87", ["RingBack"] = "#0F1E19", ["RingSector"] = "#213B31",
            ["RingCore"] = "#162B24", ["RingHover"] = "#2A4D41", ["RingPick"] = "#0F593D",
            ["RingOnPick"] = "#F0FFF4", ["RingBorder"] = "#669985", ["RingDim"] = "#AAD3C2",
            ["RingDisabled"] = "#BDD9CA",
        });

        static readonly SettingsTheme AmberPalette = new SettingsTheme(new Dictionary<string, string>
        {
            ["Back"] = "#1B1512", ["Panel"] = "#291D18", ["Line"] = "#956955",
            ["Ink"] = "#FFF6EB", ["Muted"] = "#E1C5B1", ["Quiet"] = "#D0AC95",
            ["Accent"] = "#FFC285", ["Warn"] = "#FFE0A4", ["ActiveBack"] = "#523526",
            ["Field"] = "#221713", ["Button"] = "#3C2820", ["Primary"] = "#FFC285",
            ["PrimaryBorder"] = "#FFD5AD", ["PrimaryInk"] = "#361D10", ["HoverBorder"] = "#C18B6B",
            ["ScrollTrack"] = "#2E2019", ["ScrollGrip"] = "#A36F52", ["ScrollHover"] = "#D4AA86",
            ["Selection"] = "#6E4531", ["OptionBack"] = "#462C21", ["PopupBack"] = "#32221A",
            ["PopupLine"] = "#A37561", ["RingBack"] = "#1D1512", ["RingSector"] = "#3B2A22",
            ["RingCore"] = "#2C1D16", ["RingHover"] = "#54392A", ["RingPick"] = "#FFC186",
            ["RingOnPick"] = "#351F10", ["RingBorder"] = "#B28469", ["RingDim"] = "#DFC0A8",
            ["RingDisabled"] = "#DDBFAA",
        });

        static readonly Dictionary<string, SettingsTheme> Themes = new Dictionary<string, SettingsTheme>(StringComparer.Ordinal)
        {
            [Graphite] = Dark, [Lilac] = Light, [Cyberpunk] = CyberpunkPalette,
            [Emerald] = EmeraldPalette, [Amber] = AmberPalette,
        };

        internal Brush Text => colors["Ink"];
        internal Brush Back => colors["Back"];
        internal Brush Panel => colors["Panel"];
        internal Brush Line => colors["Line"];
        internal Brush Muted => colors["Muted"];
        internal Brush Quiet => colors["Quiet"];
        internal Brush Accent => colors["Accent"];
        internal Brush Warn => colors["Warn"];
        internal Brush ActiveBack => colors["ActiveBack"];
        internal Brush Field => colors["Field"];
        internal Brush Button => colors["Button"];
        internal Brush Primary => colors["Primary"];
        internal Brush PrimaryInk => colors["PrimaryInk"];
        internal Brush RingBack => colors["RingBack"];
        internal Brush RingSector => colors["RingSector"];
        internal Brush RingCore => colors["RingCore"];
        internal Brush RingHover => colors["RingHover"];
        internal Brush RingPick => colors["RingPick"];
        internal Brush RingOnPick => colors["RingOnPick"];
        internal Brush RingBorder => colors["RingBorder"];
        internal Brush RingDim => colors["RingDim"];
        internal Brush RingDisabled => colors["RingDisabled"];

        SettingsTheme(Dictionary<string, string> palette)
        {
            foreach (var color in palette)
            {
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color.Value));
                brush.Freeze();
                colors.Add(color.Key, brush);
            }
        }

        internal static bool IsKnown(string value) => value != null && Themes.ContainsKey(value);
        internal static string Normalize(string value) => IsKnown(value) ? value : Graphite;
        internal static SettingsTheme Resolve(string value) => Themes[Normalize(value)];

        internal static ResourceDictionary Make(string value = Graphite)
        {
            var resources = (ResourceDictionary)XamlReader.Parse(Templates);
            foreach (var color in Resolve(value).colors) resources[color.Key] = color.Value;
            return resources;
        }

        const string Templates = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
    <Style x:Key='RingButton' TargetType='Button'>
        <Setter Property='Foreground' Value='{DynamicResource Ink}'/>
        <Setter Property='Background' Value='{DynamicResource Button}'/>
        <Setter Property='BorderBrush' Value='{DynamicResource Line}'/>
        <Setter Property='BorderThickness' Value='1'/>
        <Setter Property='Padding' Value='13,5'/>
        <Setter Property='MinHeight' Value='33'/>
        <Setter Property='FontWeight' Value='SemiBold'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
        <Setter Property='Template'>
          <Setter.Value>
            <ControlTemplate TargetType='Button'>
              <Border x:Name='surface' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'
                      BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='7' Padding='{TemplateBinding Padding}'>
                <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'
                                  VerticalAlignment='{TemplateBinding VerticalContentAlignment}' RecognizesAccessKey='True'/>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property='IsMouseOver' Value='True'>
                  <Setter TargetName='surface' Property='BorderBrush' Value='{DynamicResource HoverBorder}'/>
                </Trigger>
                <Trigger Property='IsKeyboardFocused' Value='True'>
                  <Setter TargetName='surface' Property='BorderBrush' Value='{DynamicResource Accent}'/>
                </Trigger>
                <Trigger Property='IsPressed' Value='True'>
                  <Setter TargetName='surface' Property='Opacity' Value='0.8'/>
                </Trigger>
                <Trigger Property='IsEnabled' Value='False'>
                  <Setter Property='Opacity' Value='0.48'/>
                  <Setter Property='Cursor' Value='Arrow'/>
                </Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
    </Style>
    <Style x:Key='RingPrimary' TargetType='Button' BasedOn='{StaticResource RingButton}'>
        <Setter Property='Background' Value='{DynamicResource Primary}'/>
        <Setter Property='BorderBrush' Value='{DynamicResource PrimaryBorder}'/>
        <Setter Property='Foreground' Value='{DynamicResource PrimaryInk}'/>
    </Style>
    <Style x:Key='RingScrollRepeat' TargetType='RepeatButton'>
        <Setter Property='Focusable' Value='False'/>
        <Setter Property='Template'>
          <Setter.Value>
            <ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>
          </Setter.Value>
        </Setter>
    </Style>
    <Style TargetType='ScrollBar'>
        <Setter Property='Width' Value='11'/>
        <Setter Property='Template'>
          <Setter.Value>
            <ControlTemplate TargetType='ScrollBar'>
              <Border Background='{DynamicResource ScrollTrack}' CornerRadius='5' Margin='1,0,1,0' Padding='1'>
                <Track x:Name='PART_Track' IsDirectionReversed='True' Orientation='{TemplateBinding Orientation}'>
                  <Track.DecreaseRepeatButton>
                    <RepeatButton Command='ScrollBar.PageUpCommand' Style='{StaticResource RingScrollRepeat}'/>
                  </Track.DecreaseRepeatButton>
                  <Track.Thumb>
                    <Thumb MinHeight='22'>
                      <Thumb.Template>
                        <ControlTemplate TargetType='Thumb'>
                          <Border x:Name='grip' Background='{DynamicResource ScrollGrip}' CornerRadius='4'/>
                          <ControlTemplate.Triggers>
                            <Trigger Property='IsMouseOver' Value='True'>
                              <Setter TargetName='grip' Property='Background' Value='{DynamicResource ScrollHover}'/>
                            </Trigger>
                            <Trigger Property='IsDragging' Value='True'>
                              <Setter TargetName='grip' Property='Background' Value='{DynamicResource Accent}'/>
                            </Trigger>
                          </ControlTemplate.Triggers>
                        </ControlTemplate>
                      </Thumb.Template>
                    </Thumb>
                  </Track.Thumb>
                  <Track.IncreaseRepeatButton>
                    <RepeatButton Command='ScrollBar.PageDownCommand' Style='{StaticResource RingScrollRepeat}'/>
                  </Track.IncreaseRepeatButton>
                </Track>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property='Orientation' Value='Horizontal'>
                    <Setter TargetName='PART_Track' Property='IsDirectionReversed' Value='False'/>
                </Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType='TextBox'>
        <Setter Property='Background' Value='{DynamicResource Field}'/>
        <Setter Property='Foreground' Value='{DynamicResource Ink}'/>
        <Setter Property='BorderBrush' Value='{DynamicResource Line}'/>
        <Setter Property='BorderThickness' Value='1'/>
        <Setter Property='CaretBrush' Value='{DynamicResource Accent}'/>
        <Setter Property='SelectionBrush' Value='{DynamicResource Selection}'/>
        <Setter Property='Padding' Value='9,1'/>
        <Setter Property='VerticalContentAlignment' Value='Center'/>
        <Setter Property='Template'>
          <Setter.Value>
            <ControlTemplate TargetType='TextBox'>
              <Border x:Name='surface' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'
                      BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='6' Padding='{TemplateBinding Padding}'>
                <ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property='IsMouseOver' Value='True'>
                  <Setter TargetName='surface' Property='BorderBrush' Value='{DynamicResource HoverBorder}'/>
                </Trigger>
                <Trigger Property='IsKeyboardFocused' Value='True'>
                  <Setter TargetName='surface' Property='BorderBrush' Value='{DynamicResource Accent}'/>
                </Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
    </Style>
    <Style TargetType='ComboBoxItem'>
        <Setter Property='Foreground' Value='{DynamicResource Ink}'/>
        <Setter Property='Background' Value='Transparent'/>
        <Setter Property='Padding' Value='9,5'/>
        <Setter Property='Template'>
          <Setter.Value>
            <ControlTemplate TargetType='ComboBoxItem'>
              <Border x:Name='item' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}' CornerRadius='4'>
                <ContentPresenter/>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property='IsHighlighted' Value='True'>
                  <Setter TargetName='item' Property='Background' Value='{DynamicResource OptionBack}'/>
                </Trigger>
                <Trigger Property='IsSelected' Value='True'>
                  <Setter Property='Foreground' Value='{DynamicResource Accent}'/>
                </Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
    </Style>
    <Style TargetType='ComboBox'>
        <Setter Property='Foreground' Value='{DynamicResource Ink}'/>
        <Setter Property='Background' Value='{DynamicResource Field}'/>
        <Setter Property='BorderBrush' Value='{DynamicResource Line}'/>
        <Setter Property='BorderThickness' Value='1'/>
        <Setter Property='HorizontalContentAlignment' Value='Left'/>
        <Setter Property='Padding' Value='9,1,25,1'/>
        <Setter Property='MaxDropDownHeight' Value='245'/>
        <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
        <Setter Property='Template'>
          <Setter.Value>
            <ControlTemplate TargetType='ComboBox'>
              <Grid>
                <ToggleButton Focusable='False' ClickMode='Press' x:Name='toggle'
                    IsChecked='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'>
                  <ToggleButton.Template>
                    <ControlTemplate TargetType='ToggleButton'>
                      <Border x:Name='surface' Background='{Binding Background, RelativeSource={RelativeSource AncestorType=ComboBox}}'
                          BorderBrush='{Binding BorderBrush, RelativeSource={RelativeSource AncestorType=ComboBox}}' BorderThickness='1' CornerRadius='6'>
                        <Path HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,10,0'
                              Data='M 0 0 L 4 4 L 8 0' Stroke='{DynamicResource Muted}' StrokeThickness='1.35'/>
                      </Border>
                      <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'>
                          <Setter TargetName='surface' Property='BorderBrush' Value='{DynamicResource HoverBorder}'/>
                        </Trigger>
                        <Trigger Property='IsChecked' Value='True'>
                          <Setter TargetName='surface' Property='BorderBrush' Value='{DynamicResource Accent}'/>
                        </Trigger>
                      </ControlTemplate.Triggers>
                    </ControlTemplate>
                  </ToggleButton.Template>
                </ToggleButton>
                <ContentPresenter Margin='{TemplateBinding Padding}' IsHitTestVisible='False'
                    VerticalAlignment='Center' Content='{TemplateBinding SelectionBoxItem}'
                    ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'/>
                <Popup x:Name='PART_Popup' Placement='Bottom' IsOpen='{TemplateBinding IsDropDownOpen}'
                       AllowsTransparency='True' Focusable='False'>
                  <Border Background='{DynamicResource PopupBack}' Padding='4' BorderThickness='1' CornerRadius='7'
                        BorderBrush='{DynamicResource PopupLine}' MinWidth='{TemplateBinding ActualWidth}'>
                    <ScrollViewer MaxHeight='{TemplateBinding MaxDropDownHeight}' SnapsToDevicePixels='True'>
                      <ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/>
                    </ScrollViewer>
                  </Border>
                </Popup>
              </Grid>
              <ControlTemplate.Triggers>
                <Trigger Property='IsKeyboardFocusWithin' Value='True'>
                  <Setter Property='BorderBrush' Value='{DynamicResource Accent}'/>
                </Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
    </Style>
</ResourceDictionary>";
    }
}
