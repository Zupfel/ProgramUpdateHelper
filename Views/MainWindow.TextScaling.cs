using System.Windows;
using System.Windows.Input;

namespace ProgramUpdateHelper.Views;

/// <summary>
/// Manages the persisted interface text scale without changing the Windows DPI setting.
/// </summary>
public partial class MainWindow
{
	/// <summary>
	/// Smallest permitted relative text size.
	/// </summary>
	private const double MIN_TEXT_SCALE = 0.75;

	/// <summary>
	/// Largest permitted relative text size.
	/// </summary>
	private const double MAX_TEXT_SCALE = 1.75;

	/// <summary>
	/// Relative text size increment per wheel notch.
	/// </summary>
	private const double TEXT_SCALE_STEP = 0.05;

	/// <summary>
	/// Current user-selected interface text scale.
	/// </summary>
	private double _textScale = 1.0;

	/// <summary>
	/// Applies the saved scale and registers the mouse wheel handler.
	/// </summary>
	private void InitializeTextScaling()
	{
		ApplyTextScaling();

		PreviewMouseWheel += OnTextScaleMouseWheel;
	}

	/// <summary>
	/// Updates the shared font resources used by the interface and dialogs.
	/// </summary>
	private void ApplyTextScaling()
	{
		foreach (int size in new[] { 12, 15, 16, 22 })
		{
			Application.Current.Resources[$"TextSize{size}"] = size * _textScale;
		}
	}

	/// <summary>
	/// Adjusts the text size when Control is pressed and preserves ordinary wheel scrolling otherwise.
	/// </summary>
	/// <param name="sender">Window receiving the routed mouse wheel event.</param>
	/// <param name="e">Mouse wheel direction and event handling state.</param>
	private void OnTextScaleMouseWheel(
		object sender,
		MouseWheelEventArgs e
	)
	{
		if ((Keyboard.Modifiers & ModifierKeys.Control) == 0 || e.Delta == 0)
		{
			return;
		}

		e.Handled = true;

		double next = Math.Clamp(
			Math.Round(_textScale + Math.Sign(e.Delta) * TEXT_SCALE_STEP, 2),
			MIN_TEXT_SCALE,
			MAX_TEXT_SCALE
		);

		if (next == _textScale)
		{
			return;
		}

		_textScale = next;

		ApplyTextScaling();
		SaveSettings();
	}
}
