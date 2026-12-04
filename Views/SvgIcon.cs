using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml;
using System.Xml.Linq;

namespace ProgramUpdateHelper.Views;

/// <summary>
/// Displays embedded SVG paths as native, resolution-independent WPF graphics.
/// </summary>
public sealed class SvgIcon : Image
{
	/// <summary>
	/// Caches drawings by icon name and highlight state.
	/// </summary>

	private static readonly ConcurrentDictionary<(string Name, string? Foreground, string? Highlight), DrawingImage> Cache = new();

	/// <summary>
	/// Identifies the dependency property containing the embedded icon name.
	/// </summary>
	public static readonly DependencyProperty IconNameProperty = DependencyProperty.Register(
		nameof(IconName),
		typeof(string),
		typeof(SvgIcon),
		new PropertyMetadata(string.Empty, OnIconChanged)
	);

	/// <summary>
	/// Identifies the dependency property controlling the highlight state.
	/// </summary>
	public static readonly DependencyProperty IsHighlightedProperty = DependencyProperty.Register(
		nameof(IsHighlighted),
		typeof(bool),
		typeof(SvgIcon),
		new PropertyMetadata(false, OnIconChanged)
	);

	/// <summary>
	/// Gets or sets the name of the embedded SVG icon.
	/// </summary>
	public string IconName
	{
		get => (string)GetValue(IconNameProperty);
		set => SetValue(IconNameProperty, value);
	}

	/// <summary>
	/// Gets or sets whether the icon uses its highlight color.
	/// </summary>
	public bool IsHighlighted
	{
		get => (bool)GetValue(IsHighlightedProperty);
		set => SetValue(IsHighlightedProperty, value);
	}

	/// <summary>
	/// Identifies the brush used for IconForeground.
	/// </summary>
	public static readonly DependencyProperty IconForegroundProperty = DependencyProperty.Register(
		nameof(IconForeground),
		typeof(Brush),
		typeof(SvgIcon),
		new PropertyMetadata(Brushes.White, OnIconChanged)
	);

	/// <summary>
	/// Gets or sets the theme brush for IconForeground.
	/// </summary>
	public Brush IconForeground
	{
		get => (Brush)GetValue(IconForegroundProperty);
		set => SetValue(IconForegroundProperty, value);
	}

	/// <summary>
	/// Identifies the brush used for DangerHighlight.
	/// </summary>
	public static readonly DependencyProperty DangerHighlightProperty = DependencyProperty.Register(
		nameof(DangerHighlight),
		typeof(Brush),
		typeof(SvgIcon),
		new PropertyMetadata(Brushes.White, OnIconChanged)
	);

	/// <summary>
	/// Gets or sets the theme brush for DangerHighlight.
	/// </summary>
	public Brush DangerHighlight
	{
		get => (Brush)GetValue(DangerHighlightProperty);
		set => SetValue(DangerHighlightProperty, value);
	}

	/// <summary>
	/// Identifies the brush used for SuccessHighlight.
	/// </summary>
	public static readonly DependencyProperty SuccessHighlightProperty = DependencyProperty.Register(
		nameof(SuccessHighlight),
		typeof(Brush),
		typeof(SvgIcon),
		new PropertyMetadata(Brushes.White, OnIconChanged)
	);

	/// <summary>
	/// Gets or sets the theme brush for SuccessHighlight.
	/// </summary>
	public Brush SuccessHighlight
	{
		get => (Brush)GetValue(SuccessHighlightProperty);
		set => SetValue(SuccessHighlightProperty, value);
	}

	/// <summary>
	/// Identifies the brush used for WarningHighlight.
	/// </summary>
	public static readonly DependencyProperty WarningHighlightProperty = DependencyProperty.Register(
		nameof(WarningHighlight),
		typeof(Brush),
		typeof(SvgIcon),
		new PropertyMetadata(Brushes.White, OnIconChanged)
	);

	/// <summary>
	/// Gets or sets the theme brush for WarningHighlight.
	/// </summary>
	public Brush WarningHighlight
	{
		get => (Brush)GetValue(WarningHighlightProperty);
		set => SetValue(WarningHighlightProperty, value);
	}

	/// <summary>
	/// Identifies the brush used for NavigationHighlight.
	/// </summary>
	public static readonly DependencyProperty NavigationHighlightProperty = DependencyProperty.Register(
		nameof(NavigationHighlight),
		typeof(Brush),
		typeof(SvgIcon),
		new PropertyMetadata(Brushes.White, OnIconChanged)
	);

	/// <summary>
	/// Gets or sets the theme brush for NavigationHighlight.
	/// </summary>
	public Brush NavigationHighlight
	{
		get => (Brush)GetValue(NavigationHighlightProperty);
		set => SetValue(NavigationHighlightProperty, value);
	}

	/// <summary>
	/// Updates the displayed drawing when an icon dependency property changes.
	/// </summary>
	/// <param name="sender">Object whose dependency property changed.</param>
	/// <param name="args">Dependency property change arguments.</param>
	private static void OnIconChanged(
		DependencyObject sender,
		DependencyPropertyChangedEventArgs args
	)
	{
		var icon = (SvgIcon)sender;

		icon.Source = string.IsNullOrEmpty(icon.IconName) ? null : Cache.GetOrAdd(
			(icon.IconName, BrushColor(icon.IconForeground), icon.IsHighlighted ? icon.GetHighlightColor(icon.IconName) : null),
			key => Load(key.Name, key.Foreground, key.Highlight)
		);
	}

	/// <summary>
	/// Loads local embedded SVG paths with a consistent viewBox.
	/// </summary>
	/// <param name="name">Name of the embedded SVG icon.</param>
	/// <param name="foreground">Theme foreground for monochrome paths.</param>
	/// <param name="highlight">Optional semantic highlight color.</param>
	/// <returns>The frozen drawing representing the SVG icon.</returns>
	/// <exception cref="ArgumentException">The icon name is invalid.</exception>
	/// <exception cref="FileNotFoundException">The embedded SVG resource is missing.</exception>
	/// <exception cref="InvalidDataException">The SVG contains unsupported elements or missing data.</exception>
	private static DrawingImage Load(
		string name,
		string? foreground,
		string? highlight
	)
	{
		if (name.Length == 0 || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
		{
			throw new ArgumentException("Invalid SVG icon name.", nameof(name));
		}

		var uri = new Uri($"pack://application:,,,/Assets/Icons/{name}.svg", UriKind.Absolute);
		var resource = Application.GetResourceStream(uri) ?? throw new FileNotFoundException("SVG icon not found.", name);

		using var stream = resource.Stream;
		using var reader = XmlReader.Create(
			stream,
			new XmlReaderSettings
			{
				DtdProcessing = DtdProcessing.Prohibit,
				XmlResolver = null
			}
		);

		var root = XDocument.Load(reader).Root ?? throw new InvalidDataException("Invalid SVG icon.");
		XNamespace svg = "http://www.w3.org/2000/svg";

		if (root.Name != svg + "svg" || (string?)root.Attribute("viewBox") != "0 0 100 100")
		{
			throw new InvalidDataException("Unsupported SVG viewBox.");
		}

		var drawing = new DrawingGroup();

		// Preserve the original spacing and scaling with a transparent viewBox.
		drawing.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 100, 100))));

		foreach (var path in root.Elements())
		{
			if (path.Name != svg + "path")
			{
				throw new InvalidDataException("Unsupported SVG element.");
			}

			string data = (string?)path.Attribute("d") ?? throw new InvalidDataException("Missing SVG path data.");
			string fill = (string?)path.Attribute("fill") ?? throw new InvalidDataException("Missing SVG fill.");
			string color = highlight ?? (name != "app" && fill.Equals("#FFFFFF", StringComparison.OrdinalIgnoreCase) ? foreground ?? fill : fill);
			var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));

			drawing.Children.Add(new GeometryDrawing(brush, null, Geometry.Parse("F0 " + data)));
		}

		var image = new DrawingImage(drawing);
		image.Freeze();

		return image;
	}

	/// <summary>
	/// Maps interactive icons to their semantic hover and focus colors.
	/// </summary>
	/// <param name="name">Name of the embedded SVG icon.</param>
	/// <returns>The highlight color, or null to preserve the original fill.</returns>
	private string? GetHighlightColor(
		string name
	) => name switch
	{
		"close" or "dialog-no" => BrushColor(DangerHighlight),
		"download" or "dialog-yes" or "checked" or "select-all" or "toggle-on" => BrushColor(SuccessHighlight),
		"select-none" => BrushColor(WarningHighlight),
		"reset-layout" or "folder-open" or "refresh" or "minimize" or "maximize" or "restore" or "unchecked" or "toggle-off" or "menu" => BrushColor(NavigationHighlight),
		_ => null
	};

	/// <summary>
	/// Extracts a solid brush color for the immutable drawing cache.
	/// </summary>
	/// <param name="brush">Brush whose solid color is requested.</param>
	/// <returns>Color string for a solid brush, or null for another brush type.</returns>
	private static string? BrushColor(
		Brush brush
	) => (brush as SolidColorBrush)?.Color.ToString();
}
