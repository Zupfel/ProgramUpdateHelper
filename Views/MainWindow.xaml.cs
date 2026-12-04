using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Management.Deployment;
using ProgramUpdateHelper.Models;
using ProgramUpdateHelper;
using ProgramUpdateHelper.Services;

namespace ProgramUpdateHelper.Views;

/// <summary>
/// Manages the package list, user selection, upgrade operations, progress reporting, and window state.
/// </summary>
public partial class MainWindow : Window
{
	/// <summary>
	/// WinGet service used for package discovery and upgrade operations.
	/// </summary>
	private readonly WinGetService _winGet = new();

	/// <summary>
	/// Observable collection backing the package table.
	/// </summary>
	private readonly ObservableCollection<PackageUpdate> _packages = [];

	/// <summary>
	/// Local settings file path.
	/// </summary>
	private readonly string _settingsPath = Path.Combine(
		Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
		"ProgramUpdateHelper",
		"settings.json"
	);

	/// <summary>
	/// Directory for installer log files.
	/// </summary>
	private readonly string _logDirectory = Path.Combine(
		Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
		"ProgramUpdateHelper",
		"Logs"
	);

	/// <summary>
	/// Indicates whether an operation currently locks the interface.
	/// </summary>
	private bool _busy;

	/// <summary>
	/// Indicates whether a package upgrade is in progress.
	/// </summary>
	private bool _upgrading;

	/// <summary>
	/// Ensures initial package discovery runs only once.
	/// </summary>
	private bool _loaded;

	/// <summary>
	/// Prevents recursive header selection updates.
	/// </summary>
	private bool _updatingSelectAll;

	/// <summary>
	/// Package currently being upgraded, if any.
	/// </summary>
	private PackageUpdate? _currentPackage;

	/// <summary>
	/// Initializes a MainWindow instance.
	/// </summary>
	public MainWindow()
	{
		InitializeComponent();

		SourceInitialized += OnSourceInitialized;
		GridPackages.ItemsSource = _packages;

		GridPackages.AddHandler(
			UIElement.PreviewMouseLeftButtonDownEvent,
			new MouseButtonEventHandler(OnGridPreviewMouseLeftButtonDown), true
		);

		RestoreSettings();

		using var identity = WindowsIdentity.GetCurrent();

		bool isAdmin = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);

		_isAdministrator = isAdmin;
		UpdateSessionText();

		UpdateSummary();

		StateChanged += OnWindowStateChanged;

		UpdateMaximizeIcon();
	}

	/// <summary>
	/// Loads available package upgrades after the window becomes visible.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private async void OnLoaded(
		object sender,
		RoutedEventArgs e
	)
	{
		if (_loaded)
		{
			return;
		}

		_loaded = true;
		InitializeWorkspace();
		InitializeTextScaling();

		ButtonRefresh.Focus();

		if (IsAutostartSession)
		{
			await RunAutostartAsync();

			return;
		}

		await RefreshAsync();
	}

	/// <summary>
	/// Refreshes the package list when the user requests it.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private async void OnRefresh(
		object sender,
		RoutedEventArgs e
	) => await RefreshAsync();

	/// <summary>
	/// Refreshes the package list after a filter changes.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private async void OnFilterChanged(
		object sender,
		RoutedEventArgs e
	)
	{
		if (_loaded)
		{
			await RefreshAsync();
		}
	}

	/// <summary>
	/// Reloads available upgrades while preventing concurrent refresh operations.
	/// </summary>
	private async Task RefreshAsync()
	{
		if (_busy)
		{
			return;
		}

		SetBusy(true);

		try
		{
			TextLog.Clear();

			await LoadPackagesAsync();
		}
		catch (Exception error)
		{
			ShowError(
				Localize("RefreshError"),
				error
			);
		}
		finally
		{
			SetBusy(false);
		}
	}

	/// <summary>
	/// Retrieves available upgrades, updates bindings, and refreshes the summary.
	/// </summary>
	private async Task LoadPackagesAsync()
	{
		WriteLog("Refreshing package list...");

		SetPhase("checking for updates");
		ProgressCurrent.IsIndeterminate = true;
		TextCurrentPercent.Text = "—";

		try
		{
			var updates = await _winGet.FindUpdatesSafeAsync(CheckIncludeUnknown.IsChecked == true);

			foreach (var package in _packages)
			{
				package.PropertyChanged -= OnPackagePropertyChanged;
			}

			_packages.Clear();

			foreach (var package in updates)
			{
				package.PropertyChanged += OnPackagePropertyChanged;

				_packages.Add(package);
			}

			ColumnSource.Visibility = updates.Select(update => update.Source)
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.Take(2)
				.Count() <= 1
					? Visibility.Collapsed
					: Visibility.Visible;

			UpdateSummary();

			if (_winGet.UsingCliFallback)
			{
				WriteLog(
					_winGet.FallbackReason ?? "Using winget.exe directly."
				);
			}

			WriteLog(
				updates.Length == 0
					? "No upgrades are currently available."
					: $"Loaded {updates.Length} upgradable package(s)."
			);
		}
		finally
		{
			ProgressCurrent.IsIndeterminate = false;
			TextCurrentPercent.Text = "0%";
			SetPhase("idle");
		}
	}

	/// <summary>
	/// Applies the header selection state to all package rows.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnSelectAllChanged(
		object sender,
		RoutedEventArgs e
	)
	{
		if (
			_updatingSelectAll
			|| sender is not CheckBox checkBox
			|| checkBox.IsChecked is null
			|| _busy
		)
		{
			return;
		}

		SetSelection(checkBox.IsChecked.Value);
	}

	/// <summary>
	/// Handles row-checkbox pointer input without toggling twice.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnGridPreviewMouseLeftButtonDown(
		object sender,
		MouseButtonEventArgs e
	)
	{
		if (_busy || e.OriginalSource is not DependencyObject source)
		{
			return;
		}

		for (DependencyObject? element = source; element is not null; element = GetParent(element))
		{
			if (element is CheckBox checkBox)
			{
				if (ReferenceEquals(checkBox, CheckSelectAll))
				{
					return;
				}

				if (checkBox.DataContext is PackageUpdate package && checkBox.IsEnabled)
				{
					package.Selected = !package.Selected;
					e.Handled = true;
				}

				return;
			}

			if (ReferenceEquals(element, GridPackages))
			{
				break;
			}
		}
	}

	/// <summary>
	/// Returns the visual or logical parent of the supplied element.
	/// </summary>
	/// <param name="item">Item whose parent is requested.</param>
	/// <returns>Visual or logical parent, or null when unavailable.</returns>
	private static DependencyObject? GetParent(
		DependencyObject item
	) => item switch
	{
		Visual => VisualTreeHelper.GetParent(item),
		System.Windows.Media.Media3D.Visual3D => VisualTreeHelper.GetParent(item),
		FrameworkContentElement content => content.Parent,
		_ => null
	};

	/// <summary>
	/// Selects or clears all loaded packages.
	/// </summary>
	/// <param name="selected">Desired package selection state.</param>
	private void SetSelection(
		bool selected
	)
	{
		foreach (var package in _packages)
		{
			package.Selected = selected;
		}
	}

	/// <summary>
	/// Updates the selection summary after a package state change.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnPackagePropertyChanged(
		object? sender,
		PropertyChangedEventArgs e
	)
	{
		if (e.PropertyName == nameof(PackageUpdate.Selected))
		{
			UpdateSummary();
		}
	}

	/// <summary>
	/// Confirms and installs the currently selected package upgrades.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private async void OnUpdateSelected(
		object sender,
		RoutedEventArgs e
	)
	{
		var selection = _packages.Where(package => package.Selected).ToArray();

		if (_busy || selection.Length == 0)
		{
			return;
		}

		if (!CustomDialogWindow.ShowYesNo(
			this,
			Title,
			string.Format(System.Globalization.CultureInfo.CurrentCulture, Localize("ConfirmUpdates"), selection.Length),
			DialogVisual.Question
		))
		{
			return;
		}

		await RunUpgradeQueueAsync(
			selection,
			CheckSilentInstall.IsChecked == true
		);
	}

	/// <summary>
	/// Installs the supplied packages using the shared manual and unattended update workflow.
	/// </summary>
	/// <param name="selection">Packages to upgrade in sequence.</param>
	/// <param name="silent">Whether to request silent installation.</param>
	private async Task RunUpgradeQueueAsync(
		PackageUpdate[] selection,
		bool silent
	)
	{
		_upgrading = true;

		SetBusy(true);

		ProgressOverall.Maximum = 100;
		ProgressOverall.Value = 0;
		TextOverallPercent.Text = "0%";

		int succeeded = 0;

		try
		{
			using var queueLock = AcquireUpgradeLock();

			await Task.Run(() => UpdateLogs.Rotate(_logDirectory));
			TextLog.Clear();

			for (int index = 0; index < selection.Length; index++)
			{
				var package = selection[index];

				if (await UpgradePackageAsync(package, silent))
				{
					succeeded++;
				}

				ProgressOverall.Value = (index + 1) * 100.0 / selection.Length;
				TextOverallPercent.Text = $"{ProgressOverall.Value:0}%";
			}

			WriteLog(
				$"Upgrade queue finished: {succeeded} succeeded, {selection.Length - succeeded} failed."
			);

			_upgrading = false;

			try
			{
				await LoadPackagesAsync();
			}
			catch (Exception error)
			{
				ShowError(
					Localize("PostRefreshError"),
					error
				);
			}
		}
		catch (Exception error)
		{
			ShowError(Localize("UpgradeError"), error);
		}
		finally
		{
			_upgrading = false;
			_currentPackage = null;
			SetCurrentPackage(null);
			SetPhase("idle");
			ProgressCurrent.IsIndeterminate = false;

			SetBusy(false);
		}
	}

	/// <summary>
	/// Matches localized installer exit-code messages produced by WinGet.
	/// </summary>
	private static readonly Regex InstallerExitCodePattern = new(
		@"(?im)^(?:Installation fehlgeschlagen mit Exitcode:|Installer failed with exit code:|Installation failed with exit code:)\s*(?<code>-?\d+)\s*$",
		RegexOptions.Compiled | RegexOptions.CultureInvariant
	);

	/// <summary>
	/// Replaces uninformative installer exit-code lines with a factual explanation for the live log.
	/// </summary>
	/// <param name="output">Original captured WinGet output.</param>
	/// <returns>WinGet output with localized failure lines expanded into English explanations.</returns>
	private static string FormatCliUpgradeOutput(
		string output
	)
	{
		return InstallerExitCodePattern.Replace(output, match =>
		{
			string code = match.Groups["code"].Value;

			return $"ERROR: Installation failed (installer exit code {code}). The installer did not provide a specific reason in this output. Check the application's installer logs or run the update using the vendor's installer for more details.";
		});
	}

	/// <summary>
	/// Installs a single package and reports its result.
	/// </summary>
	/// <param name="package">Package being processed.</param>
	/// <param name="silent">Whether to request silent installation.</param>
	/// <returns>True when the package upgrade succeeds; otherwise false.</returns>
	private async Task<bool> UpgradePackageAsync(
		PackageUpdate package,
		bool silent
	)
	{
		_currentPackage = package;
		package.Status = "Running";
		package.Phase = "Queued";
		SetCurrentPackage(package.Name);
		SetPhase("Queued");
		ProgressCurrent.Value = 0;
		TextCurrentPercent.Text = "—";
		ProgressCurrent.IsIndeterminate = true;

		string logPath = UpdateLogs.GetPath(_logDirectory, package.Id);
		string header = $"Updating {package.Name} ({package.Id}) from {package.InstalledVersion} to {package.AvailableVersion}.";
		WriteLog(header);

		var progress = new Progress<InstallProgress>(value =>
		{
			if (ReferenceEquals(_currentPackage, package))
			{
				UpdateProgress(package, value);
			}
		});

		try
		{
			File.AppendAllText(logPath, $"[{DateTime.Now:O}] {header}{Environment.NewLine}");
			WriteLog($"Package log: {logPath}");

			if (package.Package is null)
			{
				var cliResult = await _winGet.UpgradeViaCliAsync(package.Id, silent, logPath);

				File.AppendAllText(logPath, $"{cliResult.Output}{Environment.NewLine}WinGet exit code: {cliResult.ExitCode} (0x{cliResult.ExitCode:X8}){Environment.NewLine}");
				WriteLog(FormatCliUpgradeOutput(cliResult.Output));

				if (!cliResult.Success)
				{
					package.Status = "Failed";
					package.Phase = "Finished";

					WriteLog(
						$"ERROR: {package.Id}: {WinGetErrorResolver.Describe(cliResult.ExitCode)}"
					);

					return false;
				}
				package.Status = "Updated";
				package.Phase = "Finished";
				ProgressCurrent.IsIndeterminate = false;
				ProgressCurrent.Value = 100;
				TextCurrentPercent.Text = "100%";

				return true;
			}

			// Herstellerprotokolle separat temporär erfassen, damit das eigene Log erhalten bleibt.
			var result = await UpdateLogs.WithInstallerLogAsync(logPath, path => _winGet.UpgradeAsync(package, silent, path, progress));

			if (result.Status != InstallResultStatus.Ok)
			{
				string installerError = result.Status == InstallResultStatus.InstallError
					? $" Installer exit code: {result.InstallerErrorCode}."
					: "";

				throw new InvalidOperationException(
					$"{result.Status} ({WinGetService.FormatError(result.ExtendedErrorCode)}).{installerError}"
				);
			}

			File.AppendAllText(logPath, $"Result: {result.Status}; reboot required: {result.RebootRequired}{Environment.NewLine}");
			package.Status = result.RebootRequired ? "Restart required" : "Updated";
			package.Phase = "Finished";
			ProgressCurrent.Value = 100;
			TextCurrentPercent.Text = "100%";

			WriteLog(
				result.RebootRequired
					? $"Updated {package.Id}. A restart is required."
					: $"Updated {package.Id}."
			);

			return true;
		}
		catch (Exception error)
		{
			package.Status = "Failed";
			package.Phase = "Finished";

			try
			{
				File.AppendAllText(logPath, $"ERROR: {error}{Environment.NewLine}");
			}
			catch (Exception logError) when (logError is IOException or UnauthorizedAccessException)
			{
				WriteLog($"ERROR: Unable to write package log: {logError.Message}");
			}
			WriteLog($"ERROR: {package.Id}: {WinGetService.FormatError(error)}");

			return false;
		}
		finally
		{
			_currentPackage = null;
			ProgressCurrent.IsIndeterminate = false;
			SetPhase(package.Status);
		}
	}

	/// <summary>
	/// Updates the current package progress from WinGet progress events.
	/// </summary>
	/// <param name="package">Package being processed.</param>
	/// <param name="progress">WinGet installation progress information.</param>
	private void UpdateProgress(
		PackageUpdate package,
		InstallProgress progress
	)
	{
		string phase = progress.State == PackageInstallProgressState.PostInstall ? "Finishing" : progress.State.ToString();

		if (package.Phase != phase)
		{
			package.Phase = phase;
			SetPhase(phase);

			WriteLog(
				$"{package.Id}: {phase}."
			);
		}

		double? fraction = progress.State switch
		{
			PackageInstallProgressState.Downloading when progress.BytesRequired > 0 => (double)progress.BytesDownloaded / progress.BytesRequired,
			PackageInstallProgressState.Downloading when progress.DownloadProgress > 0 => progress.DownloadProgress,
			PackageInstallProgressState.Installing when progress.InstallationProgress > 0 => progress.InstallationProgress,
			PackageInstallProgressState.Finished => 1,
			_ => null,
		};

		ProgressCurrent.IsIndeterminate = fraction is null;

		if (fraction is null)
		{
			TextCurrentPercent.Text = "—";
		}
		if (fraction is double value)
		{
			ProgressCurrent.Value = Math.Clamp(value, 0, 1) * 100;
			TextCurrentPercent.Text = $"{ProgressCurrent.Value:0}%";
		}
	}

	/// <summary>
	/// Enables or disables interactive controls while an operation is running.
	/// </summary>
	/// <param name="busy">Whether controls should be disabled.</param>
	private void SetBusy(
		bool busy
	)
	{
		_busy = busy;
		ButtonRefresh.IsEnabled = !busy;
		OptionsPanel.IsEnabled = !busy;
		GridPackages.IsEnabled = !busy;

		UpdateSummary();
	}

	/// <summary>
	/// Updates package counts and the header selection indicator.
	/// </summary>
	private void UpdateSummary()
	{
		int selected = _packages.Count(package => package.Selected);
		TextSummary.Text = $"Packages: {_packages.Count} | Selected: {selected}";
		ButtonUpdateSelected.IsEnabled = !_busy && selected > 0;
		_updatingSelectAll = true;

		try
		{
			CheckSelectAll.IsChecked = _packages.Count == 0 ? false
				: selected == 0 ? false
				: selected == _packages.Count ? true : null;
			CheckSelectAll.IsEnabled = !_busy && _packages.Count > 0;
		}
		finally
		{
			_updatingSelectAll = false;
		}
	}

	/// <summary>
	/// Logs an exception and displays a modal error dialog.
	/// </summary>
	/// <param name="message">Message to display or log.</param>
	/// <param name="error">Exception that caused the failure.</param>
	private void ShowError(
		string message,
		Exception error
	)
	{
		WriteLog(
			$"ERROR: {message} {WinGetService.FormatError(error)}"
		);

		if (IsAutostartSession)
		{
			return;
		}

		CustomDialogWindow.ShowOk(
			this,
			Title,
			$"{message}{Environment.NewLine}{Environment.NewLine}{error.Message}",
			DialogVisual.Error
		);
	}

	/// <summary>
	/// Appends a time-stamped entry to the live log.
	/// </summary>
	/// <param name="message">Message to display or log.</param>
	private void WriteLog(
		string message
	)
	{
		TextLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
		TextLog.ScrollToEnd();

		if (IsAutostartSession)
		{
			AppendAutostartLog(message);
		}
	}

	/// <summary>
	/// Minimizes the main window.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnMinimize(
		object sender,
		RoutedEventArgs e
	) => WindowState = WindowState.Minimized;

	/// <summary>
	/// Toggles between maximized and restored window states.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnMaximize(
		object sender,
		RoutedEventArgs e
	)
	{
		WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
	}

	/// <summary>
	/// Updates the maximize/restore icon after a window-state change.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnWindowStateChanged(
		object? sender,
		EventArgs e
	) => UpdateMaximizeIcon();

	/// <summary>
	/// Displays the icon matching the current window state.
	/// </summary>
	private void UpdateMaximizeIcon()
	{
		ImageMaximize.IconName = WindowState == WindowState.Maximized ? "restore" : "maximize";
		ButtonMaximize.ToolTip = WindowState == WindowState.Maximized ? "Restore" : "Maximize";
	}

	/// <summary>
	/// Closes the main window.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnClose(
		object sender,
		RoutedEventArgs e
	) => Close();

	/// <summary>
	/// Drags the window or toggles maximization on a double-click.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnTitleMouseLeftButtonDown(
		object sender,
		MouseButtonEventArgs e
	)
	{
		if (e.ClickCount == 2)
		{
			WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
		}
		else if (e.LeftButton == MouseButtonState.Pressed)
		{
			DragMove();
		}
	}

	/// <summary>
	/// Prevents closing during updates and persists window settings.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnClosing(
		object? sender,
		CancelEventArgs e
	)
	{
		if (_upgrading)
		{
			e.Cancel = true;

			WriteLog(
				"An upgrade queue is running. The window can be closed once the queue finishes."
			);

			return;
		}

		SaveSettings();
		SaveWorkspace();
	}

	/// <summary>
	/// Persisted window geometry and option values.
	/// </summary>
	/// <param name="Left">Window horizontal position.</param>
	/// <param name="Top">Window vertical position.</param>
	/// <param name="Width">Window width.</param>
	/// <param name="Height">Window height.</param>
	/// <param name="Maximized">Whether the window was maximized.</param>
	/// <param name="IncludeUnknown">Whether unknown installed versions are included.</param>
	/// <param name="SilentInstall">Whether silent installation is enabled.</param>
	/// <param name="Design">Selected theme preference.</param>
	/// <param name="Language">Selected interface language.</param>
	/// <param name="LockedDocks">Identifiers of locked dock panels.</param>
	/// <param name="TextScale">Relative interface font size.</param>
	private sealed record SavedWindowSettings(
		double Left,
		double Top,
		double Width,
		double Height,
		bool Maximized,
		bool IncludeUnknown,
		bool SilentInstall,
		string Design = "System",
		string Language = "system",
		string[]? LockedDocks = null,
		double TextScale = 1.0
	);

	/// <summary>
	/// Restores saved window geometry and options when the saved bounds are visible.
	/// </summary>
	private void RestoreSettings()
	{
		try
		{
			if (!File.Exists(_settingsPath))
			{
				string legacyPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinGetUpgradeManager", "settings.json");

				if (!File.Exists(legacyPath))
				{
					return;
				}
				Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
				File.Copy(legacyPath, _settingsPath, overwrite: false);
			}

			var saved = JsonSerializer.Deserialize<SavedWindowSettings>(File.ReadAllText(_settingsPath));

			if (saved is null)
			{
				return;
			}

			CheckIncludeUnknown.IsChecked = saved.IncludeUnknown;
			CheckSilentInstall.IsChecked = saved.SilentInstall;
			_design = saved.Design;
			_language = saved.Language;
			_lockedDocks = saved.LockedDocks ?? [];
			_textScale = double.IsFinite(saved.TextScale) ? Math.Clamp(saved.TextScale, MIN_TEXT_SCALE, MAX_TEXT_SCALE) : 1.0;

			if (
				!double.IsFinite(saved.Left)
				|| !double.IsFinite(saved.Top)
				|| !double.IsFinite(saved.Width)
				|| !double.IsFinite(saved.Height)
				|| saved.Width < MinWidth
				|| saved.Height < MinHeight
			)
			{
				return;
			}

			var virtualDesktop = new Rect(
				SystemParameters.VirtualScreenLeft,
				SystemParameters.VirtualScreenTop,
				SystemParameters.VirtualScreenWidth,
				SystemParameters.VirtualScreenHeight
			);
			var previous = new Rect(
				saved.Left,
				saved.Top,
				saved.Width,
				saved.Height
			);

			previous.Intersect(virtualDesktop);

			if (previous.IsEmpty || previous.Width < 100 || previous.Height < 80)
			{
				return;
			}

			WindowStartupLocation = WindowStartupLocation.Manual;
			Left = saved.Left;
			Top = saved.Top;
			Width = saved.Width;
			Height = saved.Height;

			if (saved.Maximized)
			{
				WindowState = WindowState.Maximized;
			}
		}
		catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
		{
			WriteLog(
				$"WARNING: Unable to restore window settings: {error.Message}"
			);
		}
	}

	/// <summary>
	/// Persists window geometry and options to the application settings file.
	/// </summary>
	private void SaveSettings()
	{
		try
		{
			Rect bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
			var data = new SavedWindowSettings(bounds.Left, bounds.Top, bounds.Width, bounds.Height,
				WindowState == WindowState.Maximized, CheckIncludeUnknown.IsChecked == true,
				CheckSilentInstall.IsChecked == true, _design, _language, _lockedDocks, _textScale);
			Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
			string temp = _settingsPath + ".tmp";

			try
			{
				File.WriteAllText(temp, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
				File.Move(temp, _settingsPath, true);
			}
			finally
			{
				if (File.Exists(temp))
				{
					File.Delete(temp);
				}
			}
		}
		catch (Exception error) when (error is IOException or UnauthorizedAccessException)
		{
			WriteLog(
				$"WARNING: Unable to save window settings: {error.Message}"
			);
		}
	}

	/// <summary>
	/// Windows message requesting minimum and maximum window dimensions.
	/// </summary>
	private const int WmGetMinMaxInfo = 0x0024;

	/// <summary>
	/// Monitor lookup flag selecting the nearest monitor when no intersection exists.
	/// </summary>
	private const uint MonitorDefaultToNearest = 0x00000002;

	/// <summary>
	/// Registers the native window-message hook after the HWND is available.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments.</param>
	private void OnSourceInitialized(
		object? sender,
		EventArgs e
	)
	{
		if (PresentationSource.FromVisual(this) is HwndSource source)
		{
			source.AddHook(WindowMessageHook);
		}
	}

	/// <summary>
	/// Constrains maximization to the current monitor work area.
	/// </summary>
	/// <param name="hwnd">Native window handle.</param>
	/// <param name="message">Native Windows message identifier.</param>
	/// <param name="wParam">Native message word parameter.</param>
	/// <param name="lParam">Native message pointer parameter.</param>
	/// <param name="handled">Whether the native message was handled.</param>
	/// <returns>Zero; the handled flag indicates whether the native message was processed.</returns>
	private static IntPtr WindowMessageHook(
		IntPtr hwnd,
		int message,
		IntPtr wParam,
		IntPtr lParam,
		ref bool handled
	)
	{
		if (message != WmGetMinMaxInfo || lParam == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}

		IntPtr monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);

		if (monitor == IntPtr.Zero)
		{
			return IntPtr.Zero;
		}

		var monitorInfo = new MonitorInfo
		{
			Size = (uint)Marshal.SizeOf<MonitorInfo>()
		};

		if (!GetMonitorInfo(monitor, ref monitorInfo))
		{
			return IntPtr.Zero;
		}

		MinMaxInfo info = Marshal.PtrToStructure<MinMaxInfo>(lParam);
		info.MaxPosition.X = monitorInfo.WorkArea.Left - monitorInfo.MonitorArea.Left;
		info.MaxPosition.Y = monitorInfo.WorkArea.Top - monitorInfo.MonitorArea.Top;
		info.MaxSize.X = monitorInfo.WorkArea.Right - monitorInfo.WorkArea.Left;
		info.MaxSize.Y = monitorInfo.WorkArea.Bottom - monitorInfo.WorkArea.Top;

		Marshal.StructureToPtr(info, lParam, false);
		handled = true;

		return IntPtr.Zero;
	}

	/// <summary>
	/// Native two-dimensional point in physical monitor pixels.
	/// </summary>
	[StructLayout(LayoutKind.Sequential)]
	private struct NativePoint
	{
		/// <summary>
		/// Horizontal coordinate in physical pixels.
		/// </summary>
		public int X;

		/// <summary>
		/// Vertical coordinate in physical pixels.
		/// </summary>
		public int Y;
	}

	/// <summary>
	/// Native rectangle expressed in physical monitor pixels.
	/// </summary>
	[StructLayout(LayoutKind.Sequential)]
	private struct NativeRect
	{
		/// <summary>
		/// Left edge of the rectangle in physical pixels.
		/// </summary>
		public int Left;

		/// <summary>
		/// Top edge of the rectangle in physical pixels.
		/// </summary>
		public int Top;

		/// <summary>
		/// Right edge of the rectangle in physical pixels.
		/// </summary>
		public int Right;

		/// <summary>
		/// Bottom edge of the rectangle in physical pixels.
		/// </summary>
		public int Bottom;
	}

	/// <summary>
	/// Native monitor dimensions and usable work area.
	/// </summary>
	[StructLayout(LayoutKind.Sequential)]
	private struct MonitorInfo
	{
		/// <summary>
		/// Size of the native monitor information structure in bytes.
		/// </summary>
		public uint Size;

		/// <summary>
		/// Full monitor bounds in physical pixels.
		/// </summary>
		public NativeRect MonitorArea;

		/// <summary>
		/// Usable monitor bounds excluding reserved desktop space.
		/// </summary>
		public NativeRect WorkArea;

		/// <summary>
		/// Native monitor flags, including primary monitor status.
		/// </summary>
		public uint Flags;
	}

	/// <summary>
	/// Native maximum-window size and position constraints.
	/// </summary>
	[StructLayout(LayoutKind.Sequential)]
	private struct MinMaxInfo
	{
		/// <summary>
		/// Reserved native point required by the Windows structure layout.
		/// </summary>
		public NativePoint Reserved;

		/// <summary>
		/// Maximum window dimensions in physical pixels.
		/// </summary>
		public NativePoint MaxSize;

		/// <summary>
		/// Maximum window position relative to the monitor.
		/// </summary>
		public NativePoint MaxPosition;

		/// <summary>
		/// Minimum tracking dimensions in physical pixels.
		/// </summary>
		public NativePoint MinTrackSize;

		/// <summary>
		/// Maximum tracking dimensions in physical pixels.
		/// </summary>
		public NativePoint MaxTrackSize;
	}

	/// <summary>
	/// Returns the monitor nearest to the native window handle.
	/// </summary>
	/// <param name="windowHandle">Native window handle.</param>
	/// <param name="flags">Monitor lookup flags.</param>
	/// <returns>Native monitor handle, or zero if none was found.</returns>
	[DllImport("user32.dll", EntryPoint = "MonitorFromWindow", ExactSpelling = true)]
	private static extern IntPtr MonitorFromWindow(
		IntPtr windowHandle,
		uint flags
	);

	/// <summary>
	/// Retrieves a monitor’s dimensions and working-area bounds.
	/// </summary>
	/// <param name="monitorHandle">Native monitor handle.</param>
	/// <param name="monitorInfo">Monitor information output structure.</param>
	/// <returns>True when the native monitor information was retrieved.</returns>
	[DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetMonitorInfo(
		IntPtr monitorHandle,
		ref MonitorInfo monitorInfo
	);
}
