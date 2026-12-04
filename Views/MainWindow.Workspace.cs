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

/// <summary>
/// Manages dock layout, appearance, language and application update commands.
/// </summary>
public partial class MainWindow
{
	/// <summary>
	/// Content identifiers of docks whose movement is disabled.
	/// </summary>
	private string[] _lockedDocks = [];

	/// <summary>
	/// Whether the current Windows identity has administrator privileges.
	/// </summary>
	private bool _isAdministrator;

	/// <summary>
	/// Package name retained for refreshing localized progress labels.
	/// </summary>
	private string? _displayedPackage;

	/// <summary>
	/// Untranslated operation phase retained for localization.
	/// </summary>
	private string _displayedPhase = "idle";

	/// <summary>
	/// Selected appearance preference, including automatic system theme selection.
	/// </summary>
	private string _design = "System";

	/// <summary>
	/// Selected interface language or automatic system language detection.
	/// </summary>
	private string _language = "system";

	/// <summary>
	/// Serialized initial dock layout used for reset and recovery.
	/// </summary>
	private string _defaultLayout = string.Empty;

	/// <summary>
	/// Original live dock controls indexed by their stable content identifiers.
	/// </summary>
	private readonly Dictionary<string, object> _dockContents = new();

	/// <summary>
	/// Currently loaded application palette dictionary.
	/// </summary>
	private ResourceDictionary? _themeResources;

	/// <summary>
	/// Currently loaded localization dictionary.
	/// </summary>
	private ResourceDictionary? _languageResources;

	/// <summary>
	/// Gets the path of the persisted AvalonDock layout file.
	/// </summary>
	private string LayoutPath => Path.Combine(Path.GetDirectoryName(_settingsPath)!, "layout.xml");

	/// <summary>
	/// Lists supported culture codes and their native display names.
	/// </summary>
	private static readonly (string Code, string Name)[] SupportedLanguages =
	[
		("de", "Deutsch"),
		("en", "English"),
		("fr", "Français"),
		("es", "Español"),
		("ja", "日本語"),
		("it", "Italiano"),
		("tr", "Türkçe"),
		("pl", "Polski"),
		("pt", "Português"),
		("nl", "Nederlands")
	];

	/// <summary>
	/// Captures the original content and restores the saved workspace.
	/// </summary>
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

	/// <summary>
	/// Returns all known dock models, including hidden panels.
	/// </summary>
	/// <returns>Enumeration of all anchorable dock models, including hidden docks.</returns>
	private IEnumerable<LayoutAnchorable> GetDocks() => DockManager.Layout.Descendents().OfType<LayoutAnchorable>();

	/// <summary>
	/// Restores dock positions and reconnects the original live controls.
	/// </summary>
	/// <param name="xml">Serialized AvalonDock layout to restore.</param>
	/// <exception cref="InvalidDataException">The layout does not contain every expected dock exactly once.</exception>
	/// <exception cref="System.Xml.XmlException">The saved layout is not valid XML.</exception>
	private void RestoreLayout(
		string xml
	)
	{
		var document = System.Xml.Linq.XDocument.Parse(xml);
		var ids = document.Descendants().Where(node => node.Name.LocalName == "LayoutAnchorable")
			.Select(node => (string?)node.Attribute("ContentId")).ToArray();
		if (
			ids.Length != _dockContents.Count
			|| !_dockContents.Keys.All(id => ids.Count(value => value == id) == 1)
		)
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

	/// <summary>
	/// Persists the layout atomically alongside the application settings.
	/// </summary>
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

	/// <summary>
	/// Refreshes dock visibility checkmarks and the global lock switch when the menu opens.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments associated with the operation.</param>
	private void OnDockMenuOpened(
		object sender,
		RoutedEventArgs e
	)
	{
		UpdateDockLockSwitch();

		foreach (var item in MenuDocks.Items.OfType<MenuItem>().Where(item => item.Tag is string))
		{
			item.IsChecked = GetDocks().Any(dock => dock.ContentId == (string)item.Tag && dock.IsVisible);
		}
	}

	/// <summary>
	/// Hides rather than destroys closed dock content.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments associated with the operation.</param>
	private void OnDockClosing(
		object? sender,
		AnchorableClosingEventArgs e
	)
	{
		e.Cancel = true;
		e.Anchorable.Hide();
	}

	/// <summary>
	/// Shows or hides the selected dock.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments associated with the operation.</param>
	private void OnToggleDock(
		object sender,
		RoutedEventArgs e
	)
	{
		if (
			sender is MenuItem { Tag: string id }
			&& GetDocks().FirstOrDefault(dock => dock.ContentId == id) is { } dock
		)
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

	/// <summary>
	/// Resets the workspace to its initial arrangement.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments associated with the operation.</param>
	private void OnResetDockLayout(
		object sender,
		RoutedEventArgs e
	)
	{
		RestoreLayout(_defaultLayout);

		foreach (var dock in GetDocks().ToArray())
		{
			SetDockLock(dock, _lockedDocks.Contains(dock.ContentId));
		}
		ApplyLanguage();
		SaveWorkspace();
	}

	/// <summary>
	/// Controls whether the dock can move, float or become a tab.
	/// </summary>
	/// <param name="dock">Dock model whose movement permissions are changed.</param>
	/// <param name="locked">Whether movement, floating and document docking are disabled.</param>
	private static void SetDockLock(
		LayoutAnchorable dock,
		bool locked
	)
	{
		if (locked && dock.IsFloating)
		{
			dock.Dock();
		}
		dock.CanMove = dock.CanFloat = dock.CanDockAsTabbedDocument = !locked;
	}

	/// <summary>
	/// Applies the global lock switch to every dock, including hidden panels.
	/// </summary>
	/// <param name="sender">Checkable menu item that raised the event.</param>
	/// <param name="e">Routed click event arguments.</param>
	private void OnToggleDockLocks(
		object sender,
		RoutedEventArgs e
	)
	{
		bool locked = MenuLock.IsChecked;

		foreach (var dock in GetDocks().ToArray())
		{
			SetDockLock(dock, locked);
		}

		SaveDockLocks();
	}

	/// <summary>
	/// Marks the global switch as enabled only when every known dock is locked.
	/// Mixed lock states leave the switch off so the next click locks all docks.
	/// </summary>
	private void UpdateDockLockSwitch()
	{
		var docks = GetDocks().ToArray();

		MenuLock.IsChecked = docks.Length > 0 && docks.All(dock => !dock.CanMove);
	}

	/// <summary>
	/// Reuses the reference application's dock header pin slot.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments associated with the operation.</param>
	private void OnDockTitleLoaded(
		object sender,
		RoutedEventArgs e
	)
	{
		for (var parent = VisualTreeHelper.GetParent((DependencyObject)sender);
			parent is not null && parent is not LayoutAnchorableControl;
			parent = VisualTreeHelper.GetParent(parent))
		{
			if (
				parent is Panel panel
				&& panel.Children.OfType<DropDownButton>().FirstOrDefault() is { } dropdown
			)
			{
				dropdown.DropDownContextMenu = null;
				dropdown.ToolTip = null;
				dropdown.Template = (ControlTemplate)Resources["DockPinSlotTemplate"];
				break;
			}
		}
	}

	/// <summary>
	/// Toggles the lock of a single dock.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments associated with the operation.</param>
	private void OnDockPinClick(
		object sender,
		RoutedEventArgs e
	)
	{
		if (sender is Button { DataContext: LayoutAnchorable dock })
		{
			SetDockLock(dock, dock.CanMove);
			SaveDockLocks();
		}
		e.Handled = true;
	}

	/// <summary>
	/// Persists the IDs of locked docks.
	/// </summary>
	private void SaveDockLocks()
	{
		_lockedDocks = GetDocks().Where(dock => !dock.CanMove).Select(dock => dock.ContentId).ToArray();

		UpdateDockLockSwitch();
		SaveSettings();
	}

	/// <summary>
	/// Reapplies the system palette when Windows preferences change.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments associated with the operation.</param>
	private void OnSystemPreferenceChanged(
		object sender,
		UserPreferenceChangedEventArgs e
	)
	{
		Dispatcher.BeginInvoke(new Action(() =>
		{
			if (_design == "System" && !Dispatcher.HasShutdownStarted)
			{
				ApplyDesign();
			}
		}));
	}

	/// <summary>
	/// Replaces a resource dictionary without disturbing other resources.
	/// </summary>
	/// <param name="current">Reference to the currently loaded resource dictionary.</param>
	/// <param name="path">Application-relative path to the replacement resource dictionary.</param>
	private static void ReplaceResources(
		ref ResourceDictionary? current,
		string path
	)
	{
		var dictionaries = Application.Current.Resources.MergedDictionaries;
		var next = new ResourceDictionary
		{
			Source = new Uri($"pack://application:,,,/{path}", UriKind.Absolute)
		};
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

	/// <summary>
	/// Applies the selected palette and the corresponding AvalonDock theme.
	/// </summary>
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

	/// <summary>
	/// Switches translated interface resources and dock captions.
	/// </summary>
	private void ApplyLanguage()
	{
		if (
			_language != "system"
			&& !SupportedLanguages.Any(language => language.Code == _language)
		)
		{
			_language = "system";
		}

		string culture = _language == "system" ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : _language;

		if (!SupportedLanguages.Any(language => language.Code == culture))
		{
			culture = "en";
		}

		ReplaceResources(
			ref _languageResources,
			$"Assets/Localization/{culture}.xaml"
		);

		MenuDocks.Header = Localize("Docks");
		MenuReset.Header = Localize("ResetLayout");
		MenuLock.Header = Localize("LockDocks");
		MenuPackages.Header = Localize("Packages");
		MenuOptions.Header = Localize("Options");
		MenuProgress.Header = Localize("Progress");
		MenuLog.Header = Localize("LiveLogLabel");
		MenuDesign.Header = Localize("Design");
		MenuLanguage.Header = Localize("Language");
		MenuOther.Header = Localize("Other");
		MenuOpenLogs.Header = Localize("OpenLogs");
		MenuCheckUpdates.Header = Localize("CheckUpdates");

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
		string[] headers = ["Name", "Id", "Installed", "Available", "Source", "Status", "Phase"];

		for (int i = 0; i < headers.Length; i++)
		{
			GridPackages.Columns[i + 1].Header = Localize(headers[i]);
		}

		((DataGridTextColumn)GridPackages.Columns[6]).Binding = new Binding("Status")
		{
			Converter = new PhaseTextConverter()
		};
		((DataGridTextColumn)GridPackages.Columns[7]).Binding = new Binding("Phase")
		{
			Converter = new PhaseTextConverter()
		};
		UpdateSessionText();
		UpdateSummary();
		SetCurrentPackage(_displayedPackage);
		SetPhase(_displayedPhase);
		BuildPreferenceMenus();
	}

	/// <summary>
	/// Resolves a localized string from the active application resource dictionary.
	/// </summary>
	/// <param name="key">Stable localization resource identifier.</param>
	/// <returns>The localized text, or the resource identifier if the resource is missing.</returns>
	private static string Localize(
		string key
	) => Application.Current.TryFindResource(key) as string ?? key;

	/// <summary>
	/// Displays the current privilege level in the selected language.
	/// </summary>
	private void UpdateSessionText() => TextAdminState.Text = _isAdministrator ? "Session: Administrator |" : "Session: Standard |";

	/// <summary>
	/// Updates and retains the current package label.
	/// </summary>
	/// <param name="name">Package display name, or null when no package is active.</param>
	private void SetCurrentPackage(
		string? name
	)
	{
		_displayedPackage = name;
		TextCurrentPackage.Text = name is null ? Localize("CurrentPackageNone") : $"{Localize("CurrentPackageLabel")}: {name}";
	}

	/// <summary>
	/// Updates and retains the current operation phase.
	/// </summary>
	/// <param name="phase">Untranslated package operation phase.</param>
	private void SetPhase(
		string phase
	)
	{
		_displayedPhase = phase;
		TextCurrentPhase.Text = $"{Localize("Phase")}: {TranslatePhase(phase)}";
	}

	/// <summary>
	/// Translates known phase names without modifying WinGet state.
	/// </summary>
	/// <param name="phase">Untranslated package operation phase.</param>
	/// <returns>Localized translation of a recognized phase, or the original text.</returns>
	private static string TranslatePhase(
		string phase
	)
	{
		string? key = phase.ToLowerInvariant() switch
		{
			"idle" => "Idle",
			"checking for updates" => "Checking",
			"queued" => "Queued",
			"running" => "Running",
			"available" => "Available",
			"updated" => "Updated",
			"failed" => "Failed",
			"finished" => "Finished",
			"downloading" => "Downloading",
			"installing" => "Installing",
			"restart required" => "RestartRequired",
			"finishing" => "Finishing",
			_ => null
		};

		return key is null ? phase : Localize(key);
	}

	/// <summary>
	/// Provides one-way translation of package status and phase values for WPF bindings.
	/// </summary>
	private sealed class PhaseTextConverter : IValueConverter
	{
		/// <summary>
		/// Translates a package state for localized display without modifying the source value.
		/// </summary>
		/// <param name="value">Source value supplied by the binding engine.</param>
		/// <param name="targetType">Destination type requested by the binding engine.</param>
		/// <param name="parameter">Optional converter parameter supplied by the binding.</param>
		/// <param name="culture">Culture supplied by the binding engine.</param>
		/// <returns>Translated string for localized display, or the original binding value.</returns>
		public object Convert(
			object value,
			Type targetType,
			object parameter,
			CultureInfo culture
		) =>
			value is string text ? TranslatePhase(text) : value;

		/// <summary>
		/// Rejects reverse conversion because the display translation is one-way.
		/// </summary>
		/// <param name="value">Source value supplied by the binding engine.</param>
		/// <param name="targetType">Destination type requested by the binding engine.</param>
		/// <param name="parameter">Optional converter parameter supplied by the binding.</param>
		/// <param name="culture">Culture supplied by the binding engine.</param>
		/// <returns>Binding.DoNothing to suppress updates to the source.</returns>
		public object ConvertBack(
			object value,
			Type targetType,
			object parameter,
			CultureInfo culture
		) => Binding.DoNothing;
	}

	/// <summary>
	/// Rebuilds mutually exclusive language and appearance options.
	/// </summary>
	private void BuildPreferenceMenus()
	{
		MenuDesign.Items.Clear();

		foreach (var (value, label) in new[] { ("System", Localize("SystemDesign")), ("Dark", Localize("Dark")), ("Light", Localize("Light")), ("HighContrast", Localize("HighContrast")) })
		{
			AddPreference(
				MenuDesign,
				label,
				_design == value,
				() =>
				{
					_design = value;
					ApplyDesign();
					SaveSettings();
				}
			);
		}
		MenuLanguage.Items.Clear();

		foreach (var (value, label) in new[] { ("system", Localize("SystemLanguage")) }.Concat(SupportedLanguages))
		{
			AddPreference(
				MenuLanguage,
				label,
				_language == value,
				() =>
				{
					_language = value;
					ApplyLanguage();
					SaveSettings();
				}
			);
		}
	}

	/// <summary>
	/// Adds a selectable preference to a menu.
	/// </summary>
	/// <param name="menu">Parent menu receiving the preference item.</param>
	/// <param name="label">Localized caption of the preference item.</param>
	/// <param name="selected">Whether the item represents the active preference.</param>
	/// <param name="apply">Callback that applies and persists the selected preference.</param>
	private static void AddPreference(
		MenuItem menu,
		string label,
		bool selected,
		Action apply
	)
	{
		var item = new MenuItem
		{
			Header = label,
			IsCheckable = true,
			IsChecked = selected
		};
		item.Click += (_, _) => apply();
		menu.Items.Add(item);
	}

	/// <summary>
	/// Opens the application's actual log directory in Explorer.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments associated with the operation.</param>
	private void OnOpenLogs(
		object sender,
		RoutedEventArgs e
	)
	{
		try
		{
			Directory.CreateDirectory(_logDirectory);
			Process.Start(new ProcessStartInfo(_logDirectory) { UseShellExecute = true });
		}
		catch (Exception error)
		{
			ShowError(
				Localize("OpenLogsError"),
				error
			);
		}
	}

	/// <summary>
	/// Checks the latest stable application release without installing it.
	/// </summary>
	/// <param name="sender">Object that raised the event.</param>
	/// <param name="e">Event arguments associated with the operation.</param>
	private async void OnCheckAppUpdates(
		object sender,
		RoutedEventArgs e
	)
	{
		MenuCheckUpdates.IsEnabled = false;

		try
		{
			var release = await AppReleaseService.CheckAsync();

			if (release is null)
			{
				CustomDialogWindow.ShowOk(
					this,
					Title,
					Localize("NoRelease")
				);
			}
			else if (release.Latest > release.Current)
			{
				string message = $"{Localize("Installed")}: v{release.Current}\n{Localize("Available")}: v{release.Latest}\n\n{Localize("OpenRelease")}";

				if (CustomDialogWindow.ShowYesNo(this, Title, message))
				{
					Process.Start(new ProcessStartInfo(release.Url.AbsoluteUri) { UseShellExecute = true });
				}
			}
			else
			{
				CustomDialogWindow.ShowOk(this, Title, string.Format(CultureInfo.CurrentCulture, Localize("NoNewRelease"), release.Current));
			}
		}
		catch (Exception error)
		{
			ShowError(
				Localize("ReleaseError"),
				error
			);
		}
		finally
		{
			MenuCheckUpdates.IsEnabled = true;
		}
	}
}
