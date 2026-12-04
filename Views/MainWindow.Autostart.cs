using System.IO;
using System.Windows;
using ProgramUpdateHelper.Services;

namespace ProgramUpdateHelper.Views;

/// <summary>
/// Connects the Windows logon task to the existing package update workflow.
/// </summary>
public partial class MainWindow
{
	/// <summary>
	/// Indicates whether the application was launched for unattended updates.
	/// </summary>
	private static bool IsAutostartSession => Environment.GetCommandLineArgs().Skip(1).Contains(
		AutostartService.AUTOSTART_ARGUMENT,
		StringComparer.OrdinalIgnoreCase
	);

	/// <summary>
	/// Returns the separate session log outside the package-specific log directory.
	/// </summary>
	private string AutostartLogPath => Path.Combine(Path.GetDirectoryName(_settingsPath)!, "Autostart.log");

	/// <summary>
	/// Refreshes the checked state from the Windows Task Scheduler when the menu opens.
	/// </summary>
	/// <param name="sender">Menu that raised the event.</param>
	/// <param name="e">Routed event arguments.</param>
	private void OnAutostartMenuOpened(
		object sender,
		RoutedEventArgs e
	)
	{
		if (!ReferenceEquals(sender, e.Source))
		{
			return;
		}

		MenuAutostart.IsEnabled = !_busy;

		try
		{
			MenuAutostart.IsChecked = AutostartService.IsEnabled();
		}
		catch (Exception error)
		{
			// A failed status query must not prevent the user from attempting registration.
			WriteLog($"ERROR: Unable to query autostart task (0x{error.HResult:X8}): {error.Message}");
		}
	}

	/// <summary>
	/// Creates or removes the logon task and restores the checkbox state if Windows rejects the operation.
	/// </summary>
	/// <param name="sender">Checkable autostart menu item.</param>
	/// <param name="e">Routed event arguments.</param>
	private void OnAutostartChanged(
		object sender,
		RoutedEventArgs e
	)
	{
		bool enabled = MenuAutostart.IsChecked;

		try
		{
			AutostartService.SetEnabled(enabled);
			MenuAutostart.IsChecked = AutostartService.IsEnabled();
		}
		catch (Exception error)
		{
			MenuAutostart.IsChecked = !enabled;

			WriteLog($"ERROR: Autostart registration failed (0x{error.HResult:X8}): {error.Message}");
			ShowError(Localize("AutostartError"), error);
		}
	}

	/// <summary>
	/// Prevents concurrent manual or unattended queues from rotating the same package logs.
	/// </summary>
	/// <returns>An exclusive file handle released when the upgrade queue ends.</returns>
	/// <exception cref="IOException">Another queue owns the lock or the file cannot be opened.</exception>
	private FileStream AcquireUpgradeLock()
	{
		string directory = Path.GetDirectoryName(_settingsPath)!;
		Directory.CreateDirectory(directory);

		return new FileStream(
			Path.Combine(directory, "upgrade.lock"),
			FileMode.OpenOrCreate,
			FileAccess.ReadWrite,
			FileShare.None
		);
	}

	/// <summary>
	/// Discovers and silently upgrades all packages returned by the existing discovery rules.
	/// The application closes after completion without changing the saved silent-install preference.
	/// </summary>
	private async Task RunAutostartAsync()
	{
		SetBusy(true);

		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(AutostartLogPath)!);
			File.WriteAllText(AutostartLogPath, string.Empty);

			WriteLog("Automatic update session started.");

			await LoadPackagesAsync();

			var selection = _packages.ToArray();

			if (selection.Length > 0)
			{
				await RunUpgradeQueueAsync(selection, true);
			}
		}
		catch (Exception error)
		{
			ShowError(Localize("AutostartError"), error);
		}
		finally
		{
			WriteLog("Automatic update session ended.");
			SetBusy(false);
			Close();
		}
	}

	/// <summary>
	/// Persists unattended session messages even when no package update is available.
	/// </summary>
	/// <param name="message">Message to append to the current session log.</param>
	private void AppendAutostartLog(
		string message
	)
	{
		try
		{
			File.AppendAllText(AutostartLogPath, $"[{DateTime.Now:O}] {message}{Environment.NewLine}");
		}
		catch (Exception error) when (error is IOException or UnauthorizedAccessException)
		{
			System.Diagnostics.Debug.WriteLine(error);
		}
	}
}
