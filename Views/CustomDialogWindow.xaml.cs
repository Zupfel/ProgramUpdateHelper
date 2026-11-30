using ProgramUpdateHelper;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace ProgramUpdateHelper.Views;

/// <summary>Defines DialogVisual data used by the application.</summary>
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

/// <summary>Defines DialogButtons data used by the application.</summary>
public enum DialogButtons
{
	/// <summary>Represents the Ok dialog state.</summary>
	Ok,

	/// <summary>Represents the YesNo dialog state.</summary>
	YesNo
}

/// <summary>Displays modal confirmation and notification dialogs using the application theme.</summary>
public partial class CustomDialogWindow : Window
{
	/// <summary>Exposes the DialogTitle value for binding or application state.</summary>
	public string DialogTitle { get; }

	/// <summary>Exposes the DialogMessage value for binding or application state.</summary>
	public string DialogMessage { get; }

	/// <summary>Exposes the DialogIconSource value for binding or application state.</summary>
	public BitmapImage DialogIconSource { get; }

	/// <summary>Initializes a CustomDialogWindow instance.</summary>
	/// <param name="title">Dialog title.</param>
	/// <param name="message">Message to display or log.</param>
	/// <param name="visual">Icon category to display.</param>
	/// <param name="buttons">Dialog button configuration.</param>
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
		DialogIconSource = new BitmapImage(
			new Uri(
				$"pack://application:,,,/{GetIconPath(visual)}",
				UriKind.Absolute
			)
		);

		InitializeComponent();

		DataContext = this;

		ConfigureButtons(buttons);
	}

	/// <summary>Shows the buttons appropriate for the selected dialog mode.</summary>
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

	/// <summary>Returns the packaged resource path for the requested dialog icon.</summary>
	/// <param name="visual">Icon category to display.</param>
	/// <returns>The result of this operation.</returns>
	private static string GetIconPath(
		DialogVisual visual
	) => visual switch
	{
		DialogVisual.Success => "Assets/Icons/dialog-success.png",
		DialogVisual.Error => "Assets/Icons/dialog-error.png",
		DialogVisual.Warning => "Assets/Icons/dialog-warning.png",
		DialogVisual.Question => "Assets/Icons/dialog-question.png",
		DialogVisual.Info => "Assets/Icons/dialog-info.png",
		_ => "Assets/Icons/dialog-info.png"
	};

	/// <summary>Displays a modal confirmation dialog and returns the user decision.</summary>
	/// <param name="owner">Window owning the modal dialog.</param>
	/// <param name="title">Dialog title.</param>
	/// <param name="message">Message to display or log.</param>
	/// <param name="visual">Icon category to display.</param>
	/// <returns>The result of this operation.</returns>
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

	/// <summary>Displays a modal notification with a single confirmation action.</summary>
	/// <param name="owner">Window owning the modal dialog.</param>
	/// <param name="title">Dialog title.</param>
	/// <param name="message">Message to display or log.</param>
	/// <param name="visual">Icon category to display.</param>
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

	/// <summary>Accepts the dialog.</summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnYesClick(
		object sender,
		RoutedEventArgs e
	)
	{
		DialogResult = true;
	}

	/// <summary>Rejects the dialog.</summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnNoClick(
		object sender,
		RoutedEventArgs e
	)
	{
		DialogResult = false;
	}

	/// <summary>Closes the dialog with a positive result.</summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnOkClick(
		object sender,
		RoutedEventArgs e
	)
	{
		DialogResult = true;
	}

	/// <summary>Dismisses the dialog without confirming.</summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnCloseClick(
		object sender,
		RoutedEventArgs e
	)
	{
		DialogResult = false;
	}

	/// <summary>Moves the dialog when the title area is dragged.</summary>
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