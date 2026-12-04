using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Management.Deployment;

namespace ProgramUpdateHelper.Models;

/// <summary>
/// Represents an updateable package and notifies WPF bindings about state changes.
/// </summary>
public sealed class PackageUpdate : INotifyPropertyChanged
{
	/// <summary>
	/// Backing field for package selection.
	/// </summary>
	private bool _selected;

	/// <summary>
	/// Current upgrade status.
	/// </summary>
	private string _status = "Available";

	/// <summary>
	/// Current installation phase.
	/// </summary>
	private string _phase = "Idle";

	/// <summary>
	/// Initializes a PackageUpdate instance.
	/// </summary>
	/// <param name="package">Package being processed.</param>
	/// <param name="installed">Installed package version.</param>
	/// <param name="available">Available package version.</param>
	internal PackageUpdate(
		CatalogPackage package,
		PackageVersionInfo installed,
		PackageVersionInfo available
	)
	{
		Package = package;
		Name = package.Name;
		Id = available.Id;
		InstalledVersion = installed.Version;
		AvailableVersion = available.Version;
		Source = available.PackageCatalog.Info.Name;
	}

	/// <summary>
	/// Initializes a PackageUpdate instance.
	/// </summary>
	/// <param name="name">Package display name.</param>
	/// <param name="id">Identifier of the package to upgrade.</param>
	/// <param name="installed">Installed package version.</param>
	/// <param name="available">Available package version.</param>
	/// <param name="source">Package source.</param>
	internal PackageUpdate(
		string name,
		string id,
		string installed,
		string available,
		string source
	)
	{
		Name = name;
		Id = id;
		InstalledVersion = installed;
		AvailableVersion = available;
		Source = source;
	}

	/// <summary>
	/// Gets the native catalog package, or null when discovered through the CLI.
	/// </summary>
	internal CatalogPackage? Package { get; }

	/// <summary>
	/// Gets the display name of the package.
	/// </summary>
	public string Name { get; }

	/// <summary>
	/// Gets the unique WinGet package identifier.
	/// </summary>
	public string Id { get; }

	/// <summary>
	/// Gets the installed version reported by WinGet.
	/// </summary>
	public string InstalledVersion { get; }

	/// <summary>
	/// Gets the available upgrade version reported by WinGet.
	/// </summary>
	public string AvailableVersion { get; }

	/// <summary>
	/// Gets the package catalog source name.
	/// </summary>
	public string Source { get; }

	/// <summary>
	/// Gets or sets whether this package is selected for upgrading.
	/// </summary>
	public bool Selected
	{
		get => _selected;
		set => SetField(ref _selected, value);
	}

	/// <summary>
	/// Gets the current package upgrade status.
	/// </summary>
	public string Status
	{
		get => _status;

		internal set => SetField(ref _status, value);
	}

	/// <summary>
	/// Gets the current upgrade phase.
	/// </summary>
	public string Phase
	{
		get => _phase;

		internal set => SetField(ref _phase, value);
	}

	/// <summary>
	/// Occurs after a bindable package property changes.
	/// </summary>
	public event PropertyChangedEventHandler? PropertyChanged;

	/// <summary>
	/// Changes a model field and raises PropertyChanged if its value changed.
	/// </summary>
	/// <param name="field">Field updated with the provided value.</param>
	/// <param name="value">New value for the field.</param>
	/// <param name="propertyName">Name of the property that changed.</param>
	/// <typeparam name="T">Type of the managed value or operation result.</typeparam>

	private void SetField<T>(
		ref T field,
		T value,
		[CallerMemberName] string? propertyName = null
	)
	{
		if (!EqualityComparer<T>.Default.Equals(field, value))
		{
			field = value;

			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
		}
	}
}
