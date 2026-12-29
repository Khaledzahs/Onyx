using System.Windows;
using System.Windows.Markup;
using static Onyx.App.Native;

namespace Onyx.App;

internal static partial class Look
{
    /// <summary>Things move, unless "Animation effects" is off in Windows. A check sets it by hand.</summary>
    internal static Func<bool> Motion { get; set; } = () => SystemParameters.ClientAreaAnimation;

    /// <summary>Glides a number while a state holds, and back when it ends.</summary>
    private static string Glide(string state, string target, string property, string there, string back, double seconds)
    {
        string Move(string to) => $"""<BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName="{target}" Storyboard.TargetProperty="{property}" To="{to}" Duration="{Time(seconds)}"><DoubleAnimation.EasingFunction><CubicEase EasingMode="EaseOut"/></DoubleAnimation.EasingFunction></DoubleAnimation></Storyboard></BeginStoryboard>""";
        return $"""<Trigger Property="{state}" Value="True"><Trigger.EnterActions>{Move(there)}</Trigger.EnterActions><Trigger.ExitActions>{Move(back)}</Trigger.ExitActions></Trigger>""";
    }

    /// <summary>
    /// A state that lasts: the setter holds it, so it is right even before anything can move, and the glide only plays the way there.
    /// </summary>
    private static string Turn(string state, params (string Target, string Property, string Path, string On, string Off)[] parts)
    {
        string Move(Func<(string Target, string Property, string Path, string On, string Off), string> from) => string.Concat(parts.Select(p =>
            $"""<BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName="{p.Target}" Storyboard.TargetProperty="{p.Path}" From="{from(p)}" FillBehavior="Stop" Duration="{Time(0.2)}"><DoubleAnimation.EasingFunction><CubicEase EasingMode="EaseOut"/></DoubleAnimation.EasingFunction></DoubleAnimation></Storyboard></BeginStoryboard>"""));
        return $"""<Trigger Property="{state}" Value="True"><Trigger.EnterActions>{Move(p => p.Off)}</Trigger.EnterActions><Trigger.ExitActions>{Move(p => p.On)}</Trigger.ExitActions>"""
            + string.Concat(parts.Select(p => $"""<Setter TargetName="{p.Target}" Property="{p.Property}" Value="{p.On}"/>""")) + "</Trigger>";
    }

    private static string Time(double seconds) => TimeSpan.FromSeconds(Motion() ? seconds : 0).ToString("c");

    private static string Hover => Glide("IsMouseOver", "h", "Opacity", "1", "0", 0.14);
    private static string Press => Glide("IsPressed", "b", "(UIElement.RenderTransform).(ScaleTransform.ScaleX)", "0.95", "1", 0.12)
        + Glide("IsPressed", "b", "(UIElement.RenderTransform).(ScaleTransform.ScaleY)", "0.95", "1", 0.12);
    private const string Small = """RenderTransformOrigin="0.5,0.5"><l:Cut.RenderTransform><ScaleTransform/></l:Cut.RenderTransform>""";
    private const string Focus = """<Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="{DynamicResource Accent}"/><Setter TargetName="b" Property="Ring" Value="True"/></Trigger>""";
    private const string Dim = """<Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.5"/></Trigger>""";
    /// <summary>Two of the corners of what can be pressed are cut, all four of what holds other things.</summary>
    private const string Two = "9,0,9,0";
    /// <summary>Under the pointer the line of a control lights up. In the style and not in the template: a button with a colour of its own keeps it.</summary>
    private static string Lights(string line, string? words = null) => $$"""<Style.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter Property="BorderBrush" Value="{DynamicResource {{line}}}"/>{{(words is null ? "" : $$"""<Setter Property="Foreground" Value="{DynamicResource {{words}}}"/>""")}}</Trigger></Style.Triggers>""";
    /// <summary>What is on gives light. In a contrast theme nothing does.</summary>
    private static string Lit(int far) => Plain ? "" : $"""<UIElement.Effect><DropShadowEffect BlurRadius="{far}" ShadowDepth="0" Color="#00D4FF" Opacity="0.7"/></UIElement.Effect>""";

    /// <param name="focus">A ring in the colour of a filled button's own edge could not be seen on it, so that one gets one in the colour of the text.</param>
    private static string Pressed(string focus, string corners = Two, string inner = """<ContentPresenter Margin="{TemplateBinding Padding}" HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center"/>""") => $$"""
            <Setter Property="Cursor" Value="Hand"/>
            <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="Button">
                  <l:Cut x:Name="b" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1" CornerRadius="{{corners}}" {{Small}}
                    <Grid>
                      <l:Cut x:Name="h" Background="{DynamicResource Over}" CornerRadius="{{corners}}" Opacity="0"/>
                      {{inner}}
                    </Grid>
                  </l:Cut>
                  <ControlTemplate.Triggers>{{Hover}}{{Press}}{{focus}}{{Dim}}</ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
        """;

    /// <summary>One of several: the look of a radio button, and what of it is lit when it is chosen.</summary>
    private static string OneOf(string body, string chosen, string focus) => $$"""
            <Setter Property="Cursor" Value="Hand"/>
            <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="RadioButton">
                  {{body}}
                  <ControlTemplate.Triggers>
                    {{Hover}}{{Press}}{{Turn("IsChecked", ("on", "Opacity", "Opacity", "1", "0"))}}
                    <Trigger Property="IsChecked" Value="True">{{chosen}}</Trigger>
                    {{focus}}{{Dim}}
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
        """;

    /// <summary>The same for what has its line only in its template.</summary>
    private const string HoverLine = """<Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="{DynamicResource Accent}"/></Trigger>""";
    private static string FocusInk => Focus.Replace("Accent", "Ink");

    internal static string StylesXaml => $$$"""
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:l="clr-namespace:Onyx.App;assembly=Onyx">
          <DropShadowEffect x:Key="Glow" BlurRadius="9" ShadowDepth="0" Color="#00D4FF" Opacity="0.8"/>
          <Style TargetType="Button">
            <Setter Property="Foreground" Value="{DynamicResource Ink}"/>
            <Setter Property="Background" Value="{DynamicResource Fill}"/>
            <Setter Property="BorderBrush" Value="{DynamicResource Rim}"/>
            <Setter Property="FontFamily" Value="{{{Head}}}"/>
            <Setter Property="FontSize" Value="13.5"/>
            <Setter Property="Padding" Value="18,7"/>
            <Setter Property="MinHeight" Value="34"/>
            {{{Pressed(Focus)}}}
            {{{Lights("Accent")}}}
          </Style>
          <Style x:Key="Prominent" TargetType="Button" BasedOn="{StaticResource {x:Type Button}}">
            <Setter Property="Foreground" Value="{DynamicResource OnAct}"/>
            <Setter Property="Background" Value="{DynamicResource Act}"/>
            <Setter Property="BorderBrush" Value="{DynamicResource ActEdge}"/>
            {{{Pressed(FocusInk)}}}
          </Style>
          <!-- One line of the tray menu. -->
          <Style x:Key="Row" TargetType="Button">
            <Setter Property="Foreground" Value="{DynamicResource Ink}"/>
            <Setter Property="Background" Value="Transparent"/>
            <Setter Property="BorderBrush" Value="Transparent"/>
            <Setter Property="FontFamily" Value="{{{Head}}}"/>
            <Setter Property="FontSize" Value="14.5"/>
            <Setter Property="Padding" Value="13,9"/>
            <Setter Property="HorizontalContentAlignment" Value="Stretch"/>
            {{{Pressed(Focus)}}}
            {{{Lights("Edge", "Accent")}}}
          </Style>
          <!-- Only words, or only a sign: the logs, minimise, close, the cross on a name. -->
          <Style x:Key="Quiet" TargetType="Button">
            <Setter Property="Foreground" Value="{DynamicResource Soft}"/>
            <Setter Property="Background" Value="Transparent"/>
            <Setter Property="BorderBrush" Value="Transparent"/>
            <Setter Property="FontFamily" Value="{{{Head}}}"/>
            <Setter Property="FontSize" Value="13"/>
            <Setter Property="MinHeight" Value="26"/>
            <Setter Property="MinWidth" Value="26"/>
            {{{Pressed(Focus, "6,0,6,0")}}}
            {{{Lights("Edge", "Accent")}}}
          </Style>
          <Style x:Key="Chip" TargetType="RadioButton">
            <Setter Property="Foreground" Value="{DynamicResource Ink}"/>
            <Setter Property="Margin" Value="0,0,8,8"/>
            {{{OneOf($$"""
                <l:Cut x:Name="b" Background="{DynamicResource Fill}" BorderBrush="{DynamicResource Rim}" BorderThickness="1" CornerRadius="8,0,8,0" MinHeight="32" {{Small}}
                  <Grid>
                    <l:Cut x:Name="h" Background="{DynamicResource Over}" CornerRadius="8,0,8,0" Opacity="0"/>
                    <l:Cut x:Name="on" Background="{DynamicResource Chosen}" CornerRadius="8,0,8,0" Opacity="0"/>
                    <ContentPresenter Margin="14,5" HorizontalAlignment="Center" VerticalAlignment="Center"/>
                  </Grid>
                </l:Cut>
                """, """<Setter TargetName="b" Property="BorderBrush" Value="{DynamicResource ActEdge}"/>""", HoverLine + Focus + """
                <MultiTrigger>
                  <MultiTrigger.Conditions><Condition Property="IsChecked" Value="True"/><Condition Property="IsKeyboardFocused" Value="True"/></MultiTrigger.Conditions>
                  <Setter TargetName="b" Property="BorderBrush" Value="{DynamicResource Ink}"/>
                </MultiTrigger>
                """)}}}
          </Style>
          <!-- One of several lines, each with a few words of its own: a small frame, and a light in the chosen one. -->
          <Style x:Key="Choice" TargetType="RadioButton">
            <Setter Property="Foreground" Value="{DynamicResource Ink}"/>
            {{{OneOf($$"""
                <l:Cut x:Name="b" Background="Transparent" BorderBrush="Transparent" BorderThickness="1" CornerRadius="9,0,9,0" Margin="-10,0" {{Small}}
                  <Grid>
                    <l:Cut x:Name="h" Background="{DynamicResource Over}" CornerRadius="9,0,9,0" Opacity="0"/>
                    <DockPanel Margin="10,9">
                      <Grid DockPanel.Dock="Left" Width="16" Height="16" Margin="0,0,16,0">
                        <l:Cut Background="{DynamicResource Fill}" BorderBrush="{DynamicResource Edge}" BorderThickness="1" CornerRadius="5"/>
                        <l:Cut x:Name="on" Background="{DynamicResource Accent}" CornerRadius="2.5" Margin="4" Opacity="0"/>
                      </Grid>
                      <ContentPresenter VerticalAlignment="Center"/>
                    </DockPanel>
                  </Grid>
                </l:Cut>
                """, "", Focus)}}}
          </Style>
          <!-- A tab in the heading of a place: the chosen one stands on a bar of light, as the chosen place stands beside one. The bar hangs below the line of the heading. -->
          <Style x:Key="Tab" TargetType="RadioButton">
            <Setter Property="Foreground" Value="{DynamicResource Soft}"/>
            <Setter Property="Margin" Value="0,0,10,-4"/>
            {{{OneOf($$"""
                <l:Cut x:Name="b" Background="Transparent" BorderBrush="Transparent" BorderThickness="1" CornerRadius="9,0,0,0" {{Small}}
                  <Grid>
                    <l:Cut x:Name="h" Background="{DynamicResource Over}" CornerRadius="9,0,0,0" Opacity="0"/>
                    <ContentPresenter Margin="10,3,10,7"/>
                    <l:Cut x:Name="on" BorderThickness="0" Background="{DynamicResource Accent}" VerticalAlignment="Bottom" Height="3" Margin="10,0" Opacity="0">{{Lit(8)}}</l:Cut>
                  </Grid>
                </l:Cut>
                """, """<Setter Property="Foreground" Value="{DynamicResource Ink}"/>""", Focus)}}}
          </Style>
          <!-- One of the cards of Mind. -->
          <Style x:Key="Card" TargetType="RadioButton">
            <Setter Property="Foreground" Value="{DynamicResource Ink}"/>
            {{{OneOf($$"""
                <l:Cut x:Name="b" Background="{DynamicResource Film}" BorderBrush="{DynamicResource Rim}" BorderThickness="1" CornerRadius="14,0,14,0" {{Small}}
                  <Grid>
                    <l:Cut x:Name="h" Background="{DynamicResource Over}" CornerRadius="14,0,14,0" Opacity="0"/>
                    <l:Cut x:Name="on" Background="{DynamicResource Fill}" CornerRadius="14,0,14,0" Opacity="0"/>
                    <ContentPresenter Margin="20,18"/>
                  </Grid>
                </l:Cut>
                """, """<Setter TargetName="b" Property="BorderBrush" Value="{DynamicResource ActEdge}"/><Setter TargetName="b" Property="Bracket" Value="30"/>""", HoverLine + FocusInk)}}}
          </Style>
          <!-- A switch: what it is on the left, a slot on the right with a rail in it and a slide on the rail. The rail behind the slide and the slide are lit when it is on. -->
          <Style TargetType="CheckBox">
            <Setter Property="Foreground" Value="{DynamicResource Ink}"/>
            <Setter Property="Cursor" Value="Hand"/>
            <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="CheckBox">
                  <DockPanel Background="Transparent">
                    <l:Cut x:Name="b" DockPanel.Dock="Right" Width="54" Height="28" CornerRadius="9,0,9,0" Margin="18,0,0,0" BorderThickness="1" BorderBrush="Transparent" VerticalAlignment="Center">
                      <Grid Margin="2">
                        <l:Cut x:Name="slot" Background="{DynamicResource Fill}" BorderBrush="{DynamicResource Edge}" BorderThickness="1" CornerRadius="7,0,7,0"/>
                        <l:Cut x:Name="h" Background="{DynamicResource Over}" CornerRadius="7,0,7,0" Opacity="0"/>
                        <Border Background="{DynamicResource Edge}" Height="1" Margin="8,0" SnapsToDevicePixels="True"/>
                        <l:Cut x:Name="on" Background="{DynamicResource On}" Height="3" Margin="8,0,24,0" Opacity="0"/>
                        <l:Cut x:Name="k" Width="18" Height="12" CornerRadius="4,0,4,0" Background="{DynamicResource Knob}" HorizontalAlignment="Left" Margin="5,0">
                          <l:Cut.RenderTransform><TranslateTransform/></l:Cut.RenderTransform>
                        </l:Cut>
                      </Grid>
                    </l:Cut>
                    <ContentPresenter VerticalAlignment="Center"/>
                  </DockPanel>
                  <ControlTemplate.Triggers>
                    {{{Hover}}}{{{Turn("IsChecked", ("on", "Opacity", "Opacity", "1", "0"))}}}
                    <Trigger Property="IsChecked" Value="True">
                      <Trigger.EnterActions>{{{Slide("-20")}}}</Trigger.EnterActions>
                      <Trigger.ExitActions>{{{Slide("20")}}}</Trigger.ExitActions>
                      <Setter TargetName="k" Property="HorizontalAlignment" Value="Right"/>
                      <Setter TargetName="k" Property="Background" Value="{DynamicResource On}"/>
                      <Setter TargetName="k" Property="Effect" Value="{{{(Plain ? "{x:Null}" : "{StaticResource Glow}")}}}"/>
                      <Setter TargetName="slot" Property="BorderBrush" Value="{DynamicResource Accent}"/>
                      <Setter TargetName="slot" Property="Background" Value="{DynamicResource Chosen}"/>
                    </Trigger>
                    {{{Focus}}}{{{Dim}}}
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
          <Style TargetType="TextBox">{{{Field("TextBox")}}}</Style>
          <Style TargetType="PasswordBox">{{{Field("PasswordBox")}}}</Style>
          <Style TargetType="ComboBoxItem">
            <Setter Property="Foreground" Value="{DynamicResource Ink}"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="ComboBoxItem">
                  <l:Cut x:Name="b" Background="Transparent" BorderBrush="Transparent" BorderThickness="1" CornerRadius="6,0,6,0">
                    <Grid>
                      <l:Cut x:Name="h" Background="{DynamicResource Over}" CornerRadius="6,0,6,0" Opacity="0"/>
                      <ContentPresenter Margin="11,6"/>
                    </Grid>
                  </l:Cut>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsHighlighted" Value="True"><Setter TargetName="h" Property="Opacity" Value="1"/><Setter TargetName="b" Property="BorderBrush" Value="{DynamicResource Accent}"/></Trigger>
                    <Trigger Property="IsSelected" Value="True"><Setter TargetName="b" Property="Background" Value="{DynamicResource Chosen}"/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
          <Style TargetType="ComboBox">
            <Setter Property="Foreground" Value="{DynamicResource Ink}"/>
            <Setter Property="Cursor" Value="Hand"/>
            <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
            <Setter Property="FontFamily" Value="{{{Head}}}"/>
            <Setter Property="FontSize" Value="14"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="ComboBox">
                  <Grid>
                    <ToggleButton Focusable="False" ClickMode="Press" IsChecked="{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}">
                      <ToggleButton.Template>
                        <ControlTemplate TargetType="ToggleButton">
                          <l:Cut x:Name="b" Background="{DynamicResource Fill}" BorderBrush="{DynamicResource Edge}" BorderThickness="1" CornerRadius="9,0,9,0">
                            <Grid>
                              <l:Cut x:Name="h" Background="{DynamicResource Over}" CornerRadius="9,0,9,0" Opacity="0"/>
                              <Path HorizontalAlignment="Right" VerticalAlignment="Center" Margin="0,1,14,0" Data="M0,0 L4.5,4.5 L9,0" Stroke="{DynamicResource Accent}" StrokeThickness="1.3"/>
                            </Grid>
                          </l:Cut>
                          <ControlTemplate.Triggers>{{{Hover}}}{{{HoverLine}}}</ControlTemplate.Triggers>
                        </ControlTemplate>
                      </ToggleButton.Template>
                    </ToggleButton>
                    <TextBlock x:Name="hint" Text="{TemplateBinding Tag}" Foreground="{DynamicResource Soft}" Margin="15,8,36,8" VerticalAlignment="Center" IsHitTestVisible="False" Visibility="Collapsed"/>
                    <ContentPresenter IsHitTestVisible="False" Margin="15,8,36,8" VerticalAlignment="Center" Content="{TemplateBinding SelectionBoxItem}" ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}"/>
                    <l:Cut x:Name="f" BorderBrush="Transparent" BorderThickness="1" Ring="True" CornerRadius="9,0,9,0" IsHitTestVisible="False"/>
                    <Popup x:Name="PART_Popup" IsOpen="{TemplateBinding IsDropDownOpen}" Placement="Bottom" VerticalOffset="4" AllowsTransparency="True" Focusable="False" PopupAnimation="{{{(Motion() ? "Fade" : "None")}}}">
                      <l:Cut MinWidth="{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}" MaxHeight="{TemplateBinding MaxDropDownHeight}" Background="{DynamicResource List}" BorderBrush="{DynamicResource Edge}" BorderThickness="1" CornerRadius="10,0,10,0" Bracket="24" Padding="7">
                        <ScrollViewer VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Disabled">
                          <ItemsPresenter KeyboardNavigation.DirectionalNavigation="Contained"/>
                        </ScrollViewer>
                      </l:Cut>
                    </Popup>
                  </Grid>
                  <ControlTemplate.Triggers>
                    <Trigger Property="SelectedIndex" Value="-1"><Setter TargetName="hint" Property="Visibility" Value="Visible"/></Trigger>
                    <Trigger Property="IsKeyboardFocusWithin" Value="True"><Setter TargetName="f" Property="BorderBrush" Value="{DynamicResource Accent}"/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
          <Style TargetType="ProgressBar">
            <Setter Property="Height" Value="4"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="ProgressBar">
                  <Grid>
                    <Border x:Name="PART_Track" Background="{DynamicResource Track}"/>
                    <Border x:Name="PART_Indicator" Background="{DynamicResource Accent}" HorizontalAlignment="Left">{{{Lit(8)}}}</Border>
                  </Grid>
                  <ControlTemplate.Triggers>{{{(Motion() ? Breathe : "")}}}</ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
          <Style TargetType="ToolTip">
            <Setter Property="Foreground" Value="{DynamicResource Ink}"/>
            <Setter Property="FontFamily" Value="{{{Font}}}"/>
            <Setter Property="FontSize" Value="13"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="ToolTip">
                  <l:Cut Background="{DynamicResource List}" BorderBrush="{DynamicResource Edge}" BorderThickness="1" CornerRadius="7,0,7,0" Padding="11,6"><ContentPresenter/></l:Cut>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
          <!-- Only upright scroll bars are used: a light on a hairline, no arrows. -->
          <Style TargetType="ScrollBar">
            <Setter Property="Width" Value="10"/>
            <Setter Property="MinWidth" Value="10"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="ScrollBar">
                  <Grid Background="Transparent">
                    <Border Background="{DynamicResource Track}" Width="1" SnapsToDevicePixels="True"/>
                    <Track x:Name="PART_Track" IsDirectionReversed="True">
                      <Track.DecreaseRepeatButton><RepeatButton Command="ScrollBar.PageUpCommand" Opacity="0" Focusable="False"/></Track.DecreaseRepeatButton>
                      <Track.IncreaseRepeatButton><RepeatButton Command="ScrollBar.PageDownCommand" Opacity="0" Focusable="False"/></Track.IncreaseRepeatButton>
                      <Track.Thumb>
                        <Thumb>
                          <Thumb.Template>
                            <ControlTemplate TargetType="Thumb">
                              <Grid Background="Transparent"><Border x:Name="h" Background="{DynamicResource Accent}" Width="3" Opacity="0.6" SnapsToDevicePixels="True"/></Grid>
                              <ControlTemplate.Triggers>{{{Glide("IsMouseOver", "h", "Opacity", "1", "0.6", 0.14)}}}</ControlTemplate.Triggers>
                            </ControlTemplate>
                          </Thumb.Template>
                        </Thumb>
                      </Track.Thumb>
                    </Track>
                  </Grid>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
        </ResourceDictionary>
        """;

    /// <summary>The knob of a switch goes the way it went: it starts where it was and ends where the setter put it.</summary>
    private static string Slide(string from) => $"""<BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName="k" Storyboard.TargetProperty="(UIElement.RenderTransform).(TranslateTransform.X)" From="{from}" To="0" Duration="{Time(0.22)}"><DoubleAnimation.EasingFunction><CubicEase EasingMode="EaseOut"/></DoubleAnimation.EasingFunction></DoubleAnimation></Storyboard></BeginStoryboard>""";

    /// <summary>A bar with no known end fills the whole track, so it breathes instead.</summary>
    private const string Breathe = """<Trigger Property="IsIndeterminate" Value="True"><Trigger.EnterActions><BeginStoryboard x:Name="breathe"><Storyboard><DoubleAnimation Storyboard.TargetName="PART_Indicator" Storyboard.TargetProperty="Opacity" From="0.9" To="0.3" Duration="0:0:0.9" AutoReverse="True" RepeatBehavior="Forever"/></Storyboard></BeginStoryboard></Trigger.EnterActions><Trigger.ExitActions><StopStoryboard BeginStoryboardName="breathe"/></Trigger.ExitActions></Trigger>""";

    /// <summary>A box to type in. The Tag is what it says while it is empty.</summary>
    private static string Field(string type) => $$"""
            <Setter Property="Foreground" Value="{DynamicResource Ink}"/>
            <Setter Property="CaretBrush" Value="{DynamicResource Accent}"/>
            <Setter Property="SelectionBrush" Value="{DynamicResource Accent}"/>
            <Setter Property="Background" Value="{DynamicResource Fill}"/>
            <Setter Property="BorderBrush" Value="{DynamicResource Edge}"/>
            <Setter Property="BorderThickness" Value="1"/>
            <Setter Property="Padding" Value="11,7"/>
            <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="{{type}}">
                  <l:Cut x:Name="b" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="9,0,9,0">
                    <Grid>
                      <TextBlock x:Name="hint" Text="{TemplateBinding Tag}" Foreground="{DynamicResource Soft}" Margin="{TemplateBinding Padding}" Padding="3,0,0,0" VerticalAlignment="Center" IsHitTestVisible="False" Visibility="Collapsed" TextTrimming="CharacterEllipsis"/>
                      <ScrollViewer x:Name="PART_ContentHost" VerticalAlignment="Center"/>
                    </Grid>
                  </l:Cut>
                  <ControlTemplate.Triggers>
                    {{(type == "TextBox" ? """<Trigger Property="Text" Value=""><Setter TargetName="hint" Property="Visibility" Value="Visible"/></Trigger>""" : "")}}
                    {{Focus}}{{Dim}}
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
            {{Lights("Accent")}}
        """;

    private static (bool Moves, bool Plain, ResourceDictionary? All)? styles;

    /// <summary>The button, chip, switch, field, list and scroll bar styles. A parse failure is logged and leaves the default look.</summary>
    public static ResourceDictionary? Styles()
    {
        var moves = Motion();
        if (styles is { } s && s.Moves == moves && s.Plain == Plain) return s.All;
        ResourceDictionary? all = null;
        try { all = (ResourceDictionary)XamlReader.Parse(StylesXaml); }
        catch (Exception e) { Log("styles", e); }
        styles = (moves, Plain, all);
        return all;
    }

    public static Style? Style(string name) => Styles()?[name] as Style;
    /// <summary>The one button a page wants pressed: filled.</summary>
    public static Style? Prominent => Style("Prominent");
}
