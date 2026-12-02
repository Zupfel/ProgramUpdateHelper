using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using AvalonDock;
using AvalonDock.Layout;
using AvalonDock.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using AvalonDock.Layout.Serialization;
using ProgramUpdateHelper.Services;
using Wpf.Ui.Appearance;

namespace ProgramUpdateHelper.Views;

/// <summary>Manages dock layout, appearance, language and application update commands.</summary>
public partial class MainWindow
{
	/// <summary>Stores persisted dock locks and current presentation state.</summary>
	private string[] _lockedDocks = [];
	private bool _isAdministrator;
	private string? _displayedPackage;
	private string _displayedPhase = "idle";
	private string _design = "System";
	private string _language = "system";
	private string _defaultLayout = string.Empty;
	private readonly Dictionary<string, object> _dockContents = new();
	private ResourceDictionary? _themeResources;
	private ResourceDictionary? _languageResources;
	private string LayoutPath => Path.Combine(Path.GetDirectoryName(_settingsPath)!, "layout.xml");
	private bool IsGerman => (_language == "system" ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : _language) == "de";

	/// <summary>Captures the original content and restores the saved workspace.</summary>
	private void InitializeWorkspace()
	{
		foreach (var dock in GetDocks())
		{
			_dockContents.Add(dock.ContentId, dock.Content);
		}

		using var writer = new StringWriter();
		new XmlLayoutSerializer(DockManager).Serialize(writer);
		_defaultLayout = writer.ToString();
		_themeResources = Application.Current.Resources.MergedDictionaries.First(d => d.Source?.OriginalString.Contains("/Themes/") == true);
		_languageResources = Application.Current.Resources.MergedDictionaries.First(d => d.Source?.OriginalString.Contains("/Localization/") == true);

		if (File.Exists(LayoutPath))
		{
			try
			{
				RestoreLayout(File.ReadAllText(LayoutPath));
			}
			catch (Exception error)
			{
				RestoreLayout(_defaultLayout);
				WriteLog($"WARNING: Unable to restore dock layout: {error.Message}");
			}
		}

		foreach (var dock in GetDocks().ToArray())
		{
			SetDockLock(dock, _lockedDocks.Contains(dock.ContentId));
		}
		ApplyDesign();
		ApplyLanguage();
		SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
		Closed += (_, _) => SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
	}

	/// <summary>Returns all known dock models, including hidden panels.</summary>
	private IEnumerable<LayoutAnchorable> GetDocks() => DockManager.Layout.Descendents().OfType<LayoutAnchorable>();

	/// <summary>Restores dock positions and reconnects the original live controls.</summary>
	private void RestoreLayout(
		string xml
	)
	{
		var document = System.Xml.Linq.XDocument.Parse(xml);
		var ids = document.Descendants().Where(node => node.Name.LocalName == "LayoutAnchorable")
			.Select(node => (string?)node.Attribute("ContentId")).ToArray();
		if (ids.Length != _dockContents.Count || !_dockContents.Keys.All(id => ids.Count(value => value == id) == 1))
		{
			throw new InvalidDataException("The dock layout does not contain all expected panels.");
		}
		using var input = new StringReader(xml);
		var serializer = new XmlLayoutSerializer(DockManager);
		serializer.LayoutSerializationCallback += (_, e) =>
		{
			if (e.Model.ContentId is { } id && _dockContents.TryGetValue(id, out var content))
			{
				e.Content = content;
			}
			else
			{
				e.Cancel = true;
			}
		};
		serializer.Deserialize(input);
		foreach (var dock in GetDocks())
		{
			dock.CanAutoHide = false;
		}
	}

	/// <summary>Persists the layout atomically alongside the application settings.</summary>
	private void SaveWorkspace()
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(LayoutPath)!);
			using (var writer = new StreamWriter(LayoutPath + ".tmp"))
			{
				new XmlLayoutSerializer(DockManager).Serialize(writer);
			}
			File.Move(LayoutPath + ".tmp", LayoutPath, true);
		}
		catch (Exception error)
		{
			WriteLog($"WARNING: Unable to save dock layout: {error.Message}");
		}
	}

	/// <summary>Refreshes menu checkmarks when the dock menu opens.</summary>
	private void OnDockMenuOpened(object sender, RoutedEventArgs e)
	{
		foreach (var item in MenuDocks.Items.OfType<MenuItem>().Where(item => item.Tag is string))
		{
			item.IsChecked = GetDocks().Any(dock => dock.ContentId == (string)item.Tag && dock.IsVisible);
		}
	}

	/// <summary>Hides rather than destroys closed dock content.</summary>
	private void OnDockClosing(object? sender, AnchorableClosingEventArgs e)
	{
		e.Cancel = true;
		e.Anchorable.Hide();
	}

	/// <summary>Shows or hides the selected dock.</summary>
	private void OnToggleDock(object sender, RoutedEventArgs e)
	{
		if (sender is MenuItem { Tag: string id } && GetDocks().FirstOrDefault(dock => dock.ContentId == id) is { } dock)
		{
			if (dock.IsVisible)
			{
				dock.Hide();
			}
			else
			{
				dock.Show();
				dock.IsActive = true;
			}
		}
	}

	/// <summary>Resets the workspace to its initial arrangement.</summary>
	private void OnResetDockLayout(object sender, RoutedEventArgs e)
	{
		RestoreLayout(_defaultLayout);
		foreach (var dock in GetDocks().ToArray())
		{
			SetDockLock(dock, _lockedDocks.Contains(dock.ContentId));
		}
		ApplyLanguage();
		SaveWorkspace();
	}

	/// <summary>Controls whether the dock can move, float or become a tab.</summary>
	private static void SetDockLock(LayoutAnchorable dock, bool locked)
	{
		if (locked && dock.IsFloating)
		{
			dock.Dock();
		}
		dock.CanMove = dock.CanFloat = dock.CanDockAsTabbedDocument = !locked;
	}

	/// <summary>Locks all panels in place.</summary>
	private void OnLockDocks(object sender, RoutedEventArgs e)
	{
		foreach (var dock in GetDocks().ToArray())
		{
			SetDockLock(dock, true);
		}
		SaveDockLocks();
	}

	/// <summary>Unlocks all panels for docking.</summary>
	private void OnUnlockDocks(object sender, RoutedEventArgs e)
	{
		foreach (var dock in GetDocks().ToArray())
		{
			SetDockLock(dock, false);
		}
		SaveDockLocks();
	}

	/// <summary>Reuses the reference application's dock header pin slot.</summary>
	private void OnDockTitleLoaded(object sender, RoutedEventArgs e)
	{
		for (var parent = VisualTreeHelper.GetParent((DependencyObject)sender);
			parent is not null && parent is not LayoutAnchorableControl;
			parent = VisualTreeHelper.GetParent(parent))
		{
			if (parent is Panel panel && panel.Children.OfType<DropDownButton>().FirstOrDefault() is { } dropdown)
			{
				dropdown.DropDownContextMenu = null;
				dropdown.ToolTip = null;
				dropdown.Template = (ControlTemplate)Resources["DockPinSlotTemplate"];
				break;
			}
		}
	}

	/// <summary>Toggles the lock of a single dock.</summary>
	private void OnDockPinClick(object sender, RoutedEventArgs e)
	{
		if (sender is Button { DataContext: LayoutAnchorable dock })
		{
			SetDockLock(dock, dock.CanMove);
			SaveDockLocks();
		}
		e.Handled = true;
	}

	/// <summary>Persists the IDs of locked docks.</summary>
	private void SaveDockLocks()
	{
		_lockedDocks = GetDocks().Where(dock => !dock.CanMove).Select(dock => dock.ContentId).ToArray();
		SaveSettings();
	}

	/// <summary>Reapplies the system palette when Windows preferences change.</summary>
	private void OnSystemPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
	{
		Dispatcher.BeginInvoke(new Action(() =>
		{
			if (_design == "System" && !Dispatcher.HasShutdownStarted)
			{
				ApplyDesign();
			}
		}));
	}

	/// <summary>Replaces a resource dictionary without disturbing other resources.</summary>
	private static void ReplaceResources(ref ResourceDictionary? current, string path)
	{
		var dictionaries = Application.Current.Resources.MergedDictionaries;
		var next = new ResourceDictionary { Source = new Uri($"pack://application:,,,/{path}", UriKind.Absolute) };
		int index = current is null ? -1 : dictionaries.IndexOf(current);
		if (index < 0)
		{
			dictionaries.Add(next);
		}
		else
		{
			dictionaries[index] = next;
		}
		current = next;
	}

	/// <summary>Applies the selected palette and the corresponding AvalonDock theme.</summary>
	private void ApplyDesign()
	{
		if (_design is not ("Dark" or "Light" or "HighContrast" or "System"))
		{
			_design = "System";
		}
		if (_design == "System")
		{
			ApplicationThemeManager.ApplySystemTheme();
		}
		else
		{
			ApplicationThemeManager.Apply(Enum.Parse<ApplicationTheme>(_design));
		}
		string palette = _design == "System" ? ApplicationThemeManager.GetAppTheme().ToString() : _design;
		if (palette is not ("Dark" or "Light" or "HighContrast"))
		{
			palette = "Dark";
		}
		ReplaceResources(ref _themeResources, $"Assets/Design/Themes/{palette}.xaml");
		BuildPreferenceMenus();
	}

	/// <summary>Switches translated interface resources and dock captions.</summary>
	private void ApplyLanguage()
	{
		if (_language is not ("en" or "de" or "system"))
		{
			_language = "system";
		}
		ReplaceResources(ref _languageResources, $"Assets/Localization/{(IsGerman ? "de" : "en")}.xaml");
		MenuDocks.Header = T("Docks", "Docks");
		MenuReset.Header = T("Reset layout", "Layout zurücksetzen");
		MenuLock.Header = T("Lock all docks", "Alle Docks sperren");
		MenuUnlock.Header = T("Unlock all docks", "Alle Docks entsperren");
		MenuPackages.Header = T("Packages", "Pakete");
		MenuOptions.Header = T("Options", "Optionen");
		MenuProgress.Header = T("Progress", "Fortschritt");
		MenuLog.Header = T("Live log", "Live-Protokoll");
		MenuDesign.Header = "Design";
		MenuLanguage.Header = T("Language", "Sprache");
		MenuOther.Header = T("Miscellaneous", "Sonstiges");
		MenuOpenLogs.Header = T("Open log folder", "Log-Ordner öffnen");
		MenuCheckUpdates.Header = T("Check for updates", "Updates prüfen");
		foreach (var dock in GetDocks())
		{
			dock.Title = dock.ContentId switch
			{
				"Packages" => MenuPackages.Header.ToString(),
				"Options" => MenuOptions.Header.ToString(),
				"Progress" => MenuProgress.Header.ToString(),
				"LiveLog" => MenuLog.Header.ToString(),
				_ => dock.Title
			};
		}
		string[] headers = IsGerman ? ["Name", "ID", "Installiert", "Verfügbar", "Quelle", "Status", "Phase"] : ["Name", "Id", "Installed", "Available", "Source", "Status", "Phase"];
		for (int i = 0; i < headers.Length; i++)
		{
			GridPackages.Columns[i + 1].Header = headers[i];
		}
		((DataGridTextColumn)GridPackages.Columns[6]).Binding = new Binding("Status") { Converter = new PhaseTextConverter(IsGerman) };
		((DataGridTextColumn)GridPackages.Columns[7]).Binding = new Binding("Phase") { Converter = new PhaseTextConverter(IsGerman) };
		UpdateSessionText();
		UpdateSummary();
		SetCurrentPackage(_displayedPackage);
		SetPhase(_displayedPhase);
		BuildPreferenceMenus();
	}

	/// <summary>Selects a translated string for the current interface language.</summary>
	private string T(string english, string german) => IsGerman ? german : english;

	/// <summary>Displays the current privilege level in the selected language.</summary>
	private void UpdateSessionText() => TextAdminState.Text = _isAdministrator ? "Session: Administrator |" : "Session: Standard |";

	/// <summary>Updates and retains the current package label.</summary>
	private void SetCurrentPackage(string? name)
	{
		_displayedPackage = name;
		TextCurrentPackage.Text = T($"Current package: {name ?? "none"}", $"Aktuelles Paket: {name ?? "keines"}");
	}

	/// <summary>Updates and retains the current operation phase.</summary>
	private void SetPhase(string phase)
	{
		_displayedPhase = phase;
		TextCurrentPhase.Text = $"Phase: {(IsGerman ? TranslatePhase(phase) : phase)}";
	}

	/// <summary>Translates known phase names without modifying WinGet state.</summary>
	private static string TranslatePhase(string phase) => phase.ToLowerInvariant() switch
	{
		"idle" => "Inaktiv",
		"checking for updates" => "Suche nach Updates",
		"queued" => "Warteschlange",
		"running" => "Wird ausgeführt",
		"available" => "Verfügbar",
		"updated" => "Aktualisiert",
		"failed" => "Fehlgeschlagen",
		"finished" => "Abgeschlossen",
		"downloading" => "Wird heruntergeladen",
		"installing" => "Wird installiert",
		"restart required" => "Neustart erforderlich",
		_ => phase
	};

	/// <summary>Formats the package state for display without changing its stored value.</summary>
	private sealed class PhaseTextConverter(bool german) : IValueConverter
	{
		public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
			value is string text && german ? TranslatePhase(text) : value;

		public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
	}

	/// <summary>Rebuilds mutually exclusive language and appearance options.</summary>
	private void BuildPreferenceMenus()
	{
		MenuDesign.Items.Clear();
		foreach (var (value, label) in new[] { ("System", T("System setting", "Systemeinstellung")), ("Dark", T("Dark", "Dunkel")), ("Light", T("Light", "Hell")), ("HighContrast", T("High contrast", "Hoher Kontrast")) })
		{
			AddPreference(MenuDesign, label, _design == value, () => { _design = value; ApplyDesign(); SaveSettings(); });
		}
		MenuLanguage.Items.Clear();
		foreach (var (value, label) in new[] { ("system", T("System language", "Systemsprache")), ("de", "Deutsch"), ("en", "English") })
		{
			AddPreference(MenuLanguage, label, _language == value, () => { _language = value; ApplyLanguage(); SaveSettings(); });
		}
	}

	/// <summary>Adds a selectable preference to a menu.</summary>
	private static void AddPreference(MenuItem menu, string label, bool selected, Action apply)
	{
		var item = new MenuItem { Header = label, IsCheckable = true, IsChecked = selected };
		item.Click += (_, _) => apply();
		menu.Items.Add(item);
	}

	/// <summary>Opens the application's actual log directory in Explorer.</summary>
	private void OnOpenLogs(object sender, RoutedEventArgs e)
	{
		try
		{
			Directory.CreateDirectory(_logDirectory);
			Process.Start(new ProcessStartInfo(_logDirectory) { UseShellExecute = true });
		}
		catch (Exception error)
		{
			ShowError(T("Unable to open log folder.", "Log-Ordner konnte nicht geöffnet werden."), error);
		}
	}

	/// <summary>Checks the latest stable application release without installing it.</summary>
	private async void OnCheckAppUpdates(object sender, RoutedEventArgs e)
	{
		MenuCheckUpdates.IsEnabled = false;
		try
		{
			var release = await AppReleaseService.CheckAsync();
			if (release is null)
			{
				CustomDialogWindow.ShowOk(this, Title, T("No stable release was found, or the repository is not accessible.", "Keine stabile Veröffentlichung gefunden oder Repository nicht erreichbar."));
			}
			else if (release.Latest > release.Current)
			{
				string message = T($"Installed: {release.Current}\nAvailable: {release.Latest}\n\nOpen the GitHub release?", $"Installiert: {release.Current}\nVerfügbar: {release.Latest}\n\nGitHub-Release öffnen?");
				if (CustomDialogWindow.ShowYesNo(this, Title, message))
				{
					Process.Start(new ProcessStartInfo(release.Url.AbsoluteUri) { UseShellExecute = true });
				}
			}
			else
			{
				CustomDialogWindow.ShowOk(this, Title, T($"No newer release found. Installed: {release.Current}", $"Keine neuere Version gefunden. Installiert: {release.Current}"));
			}
		}
		catch (Exception error)
		{
			ShowError(T("Application update check failed.", "Programm-Updateprüfung fehlgeschlagen."), error);
		}
		finally
		{
			MenuCheckUpdates.IsEnabled = true;
		}
	}
}
