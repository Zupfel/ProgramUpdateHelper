using ProgramUpdateHelper;
using System.Windows;
using System.Windows.Input;

namespace ProgramUpdateHelper.Views;

/// <summary>
/// Defines DialogVisual data used by the application.
/// </summary>
public enum DialogVisual
{
	/// <summary>Represents the Success dialog state.</summary>
	Success,

	/// <summary>Represents the Error dialog state.</summary>
	Error,

	/// <summary>Represents the Warning dialog state.</summary>
	Warning,

	/// <summary>Represents the Question dialog state.</summary>
	Question,

	/// <summary>Represents the Info dialog state.</summary>
	Info
}

/// <summary>
/// Defines DialogButtons data used by the application.
/// </summary>
public enum DialogButtons
{
	/// <summary>Represents the Ok dialog state.</summary>
	Ok,

	/// <summary>Represents the YesNo dialog state.</summary>
	YesNo
}

/// <summary>
/// Displays modal confirmation and notification dialogs using the application theme.
/// </summary>
public partial class CustomDialogWindow : Window
{
	/// <summary>
	/// Gets the title displayed in the custom dialog header.
	/// </summary>
	public string DialogTitle { get; }

	/// <summary>
	/// Gets the notification or confirmation message.
	/// </summary>
	public string DialogMessage { get; }

	/// <summary>
	/// Gets the embedded SVG resource name for the dialog category.
	/// </summary>
	public string DialogIconName { get; }

	/// <summary>
	/// Initializes a CustomDialogWindow instance.
	/// </summary>
	/// <param name="title">Dialog title.</param>
	/// <param name="message">Message to display or log.</param>
	/// <param name="visual">Icon category to display.</param>
	/// <param name="buttons">Dialog button configuration.</param>
	/// <exception cref="ArgumentNullException">The title or message is null.</exception>
	public CustomDialogWindow(
		string title,
		string message,
		DialogVisual visual,
		DialogButtons buttons
	)
	{
		ArgumentNullException.ThrowIfNull(title);
		ArgumentNullException.ThrowIfNull(message);

		DialogTitle = title;
		DialogMessage = message;
		DialogIconName = GetIconName(visual);

		InitializeComponent();

		DataContext = this;

		ConfigureButtons(buttons);
	}

	/// <summary>
	/// Shows the buttons appropriate for the selected dialog mode.
	/// </summary>
	/// <param name="buttons">Dialog button configuration.</param>
	private void ConfigureButtons(
		DialogButtons buttons
	)
	{
		bool buttonActive = buttons == DialogButtons.YesNo;

		ButtonYes.Visibility = buttonActive ? Visibility.Visible : Visibility.Collapsed;
		ButtonNo.Visibility = buttonActive ? Visibility.Visible : Visibility.Collapsed;
		ButtonOk.Visibility = buttonActive ? Visibility.Collapsed : Visibility.Visible;

		if (buttons == DialogButtons.YesNo)
		{
			ButtonYes.Focus();
		}
		else
		{
			ButtonOk.Focus();
		}
	}

	/// <summary>
	/// Maps a dialog category to its embedded SVG resource name.
	/// </summary>
	/// <param name="visual">Icon category to display.</param>
	/// <returns>Resource name without the SVG file extension.</returns>
	private static string GetIconName(
		DialogVisual visual
	) => visual switch
	{
		DialogVisual.Success => "dialog-success",
		DialogVisual.Error => "dialog-error",
		DialogVisual.Warning => "dialog-warning",
		DialogVisual.Question => "dialog-question",
		DialogVisual.Info => "dialog-info",
		_ => "dialog-info"
	};

	/// <summary>
	/// Displays a modal confirmation dialog and returns the user decision.
	/// </summary>
	/// <param name="owner">Window owning the modal dialog.</param>
	/// <param name="title">Dialog title.</param>
	/// <param name="message">Message to display or log.</param>
	/// <param name="visual">Icon category to display.</param>
	/// <returns>True only when the user confirms the dialog.</returns>
	/// <exception cref="ArgumentNullException">The owner, title or message is null.</exception>
	public static bool ShowYesNo(
		Window owner,
		string title,
		string message,
		DialogVisual visual = DialogVisual.Question
	)
	{
		ArgumentNullException.ThrowIfNull(owner);

		var dialog = new CustomDialogWindow(title, message, visual, DialogButtons.YesNo)
		{
			Owner = owner
		};

		return dialog.ShowDialog() == true;
	}

	/// <summary>
	/// Displays a modal notification with a single confirmation action.
	/// </summary>
	/// <param name="owner">Window owning the modal dialog.</param>
	/// <param name="title">Dialog title.</param>
	/// <param name="message">Message to display or log.</param>
	/// <param name="visual">Icon category to display.</param>
	/// <exception cref="ArgumentNullException">The owner, title or message is null.</exception>
	public static void ShowOk(
		Window owner,
		string title,
		string message,
		DialogVisual visual = DialogVisual.Info
	)
	{
		ArgumentNullException.ThrowIfNull(owner);

		var dialog = new CustomDialogWindow(title, message, visual, DialogButtons.Ok)
		{
			Owner = owner
		};

		dialog.ShowDialog();
	}

	/// <summary>
	/// Accepts the dialog.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnYesClick(
		object sender,
		RoutedEventArgs e
	)
	{
		DialogResult = true;
	}

	/// <summary>
	/// Rejects the dialog.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnNoClick(
		object sender,
		RoutedEventArgs e
	)
	{
		DialogResult = false;
	}

	/// <summary>
	/// Closes the dialog with a positive result.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnOkClick(
		object sender,
		RoutedEventArgs e
	)
	{
		DialogResult = true;
	}

	/// <summary>
	/// Dismisses the dialog without confirming.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnCloseClick(
		object sender,
		RoutedEventArgs e
	)
	{
		DialogResult = false;
	}

	/// <summary>
	/// Moves the dialog when the title area is dragged.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnTitleBarMouseLeftButtonDown(
		object sender,
		MouseButtonEventArgs e
	)
	{
		if (e.LeftButton == MouseButtonState.Pressed)
		{
			DragMove();
		}
	}
}
