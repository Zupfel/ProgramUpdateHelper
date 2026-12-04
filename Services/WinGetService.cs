using Microsoft.Management.Deployment;
using ProgramUpdateHelper.Models;

namespace ProgramUpdateHelper.Services;

/// <summary>
/// Finds available package upgrades and starts installation operations.
/// </summary>
internal sealed class WinGetService
{
	/// <summary>
	/// Gets whether subsequent discovery and installation use the WinGet executable.
	/// </summary>
	internal bool UsingCliFallback { get; private set; }

	/// <summary>
	/// Gets the diagnostic reason for switching from COM activation to the CLI.
	/// </summary>
	internal string? FallbackReason { get; private set; }

	/// <summary>
	/// Uses the WinGet API when available and otherwise falls back to the CLI.
	/// </summary>
	/// <param name="includeUnknown">Whether to include packages with unknown installed versions.</param>
	/// <returns>Task producing the available upgrades using COM or the CLI fallback.</returns>
	internal async Task<PackageUpdate[]> FindUpdatesSafeAsync(
		bool includeUnknown
	)
	{
		if (UsingCliFallback)
		{
			return await WinGetCliFallback.FindUpdatesAsync(includeUnknown);
		}

		try
		{
			return await FindUpdatesAsync(includeUnknown);
		}
		catch (System.Runtime.InteropServices.COMException error) when (error.HResult is unchecked((int)0x80073D54) or unchecked((int)0x80040154) or unchecked((int)0x80070005))
		{
			UsingCliFallback = true;
			FallbackReason = $"WinGet API activation failed ({FormatError(error)}). Using winget.exe directly.";

			return await WinGetCliFallback.FindUpdatesAsync(includeUnknown);
		}
	}

	/// <summary>
	/// Installs an upgrade through the WinGet command-line interface.
	/// </summary>
	/// <param name="id">Identifier of the package to upgrade.</param>
	/// <param name="silent">Whether to request silent installation.</param>
	/// <param name="logPath">Path where the installer or application writes its log.</param>
	/// <returns>Task producing the success flag, captured output and WinGet exit code.</returns>
	internal Task<(bool Success, string Output, int ExitCode)> UpgradeViaCliAsync(
		string id,
		bool silent,
		string logPath
	) => UpdateLogs.WithInstallerLogAsync(logPath, path => WinGetCliFallback.UpgradeAsync(id, silent, path));

	/// <summary>
	/// Retrieves available package upgrades.
	/// </summary>
	/// <param name="includeUnknown">Whether to include packages with unknown installed versions.</param>
	/// <returns>Task producing the available package upgrades.</returns>
	/// <exception cref="InvalidOperationException">WinGet cannot retrieve the available package upgrades.</exception>
	internal Task<PackageUpdate[]> FindUpdatesAsync(
		bool includeUnknown
	) => Task.Run(() =>
	{
		using var apartment = new WinGetActivation.MtaScope();

		var manager = WinGetActivation.CreatePackageManager();
		var options = WinGetActivation.CreateCatalogOptions();

		options.CompositeSearchBehavior = CompositeSearchBehavior.LocalCatalogs;

		foreach (var source in manager.GetPackageCatalogs())
		{
			source.AcceptSourceAgreements = true;

			options.Catalogs.Add(source);
		}

		if (options.Catalogs.Count == 0)
		{
			throw new InvalidOperationException(
				"No WinGet package sources are configured."
			);
		}

		var connection = manager.CreateCompositePackageCatalog(options).Connect();

		if (connection.Status != ConnectResultStatus.Ok)
		{
			throw new InvalidOperationException(
				$"WinGet could not connect to the package sources ({connection.Status}, {FormatError(connection.ExtendedErrorCode)})."
			);
		}

		var result = connection.PackageCatalog.FindPackages(WinGetActivation.CreateFindOptions());

		if (result.Status != FindPackagesResultStatus.Ok)
		{
			throw new InvalidOperationException(
				$"WinGet could not query installed packages ({result.Status}, {FormatError(result.ExtendedErrorCode)})."
			);
		}

		var updates = new List<PackageUpdate>();

		foreach (var match in result.Matches)
		{
			var package = match.CatalogPackage;
			var installed = package.InstalledVersion;

			if (
				installed is null
				|| (!includeUnknown && IsUnknown(installed.Version))
				|| !package.IsUpdateAvailable
			)
			{
				continue;
			}

			var available = package.DefaultInstallVersion;

			if (available is not null)
			{
				updates.Add(new PackageUpdate(package, installed, available));
			}
		}

		return updates.OrderBy(update => update.Name, StringComparer.CurrentCultureIgnoreCase)
			.ThenBy(update => update.Id, StringComparer.OrdinalIgnoreCase)
			.ToArray();
	});

	/// <summary>
	/// Starts a native WinGet upgrade on a COM MTA worker and forwards installation progress.
	/// </summary>
	/// <param name="update">Package update containing the native catalog object.</param>
	/// <param name="silent">Whether to request silent installation.</param>
	/// <param name="logPath">Path where the installer or application writes its log.</param>
	/// <param name="progress">Receiver for native installation progress notifications.</param>
	/// <returns>Task producing the native WinGet installation result.</returns>
	internal Task<InstallResult> UpgradeAsync(
		PackageUpdate update,
		bool silent,
		string logPath,
		IProgress<InstallProgress> progress
	) => Task.Run(async () =>
	{
		using var apartment = new WinGetActivation.MtaScope();

		var manager = WinGetActivation.CreatePackageManager();
		var options = WinGetActivation.CreateInstallOptions();

		options.PackageInstallMode = silent ? PackageInstallMode.Silent : PackageInstallMode.Default;
		options.AcceptPackageAgreements = true;
		options.LogOutputPath = logPath;

		return await manager.UpgradePackageAsync(update.Package!, options)
			.AsTask(progress)
			.ConfigureAwait(false);
	});

	/// <summary>
	/// Formats an exception with its HRESULT and message.
	/// </summary>
	/// <param name="error">Exception that caused the failure.</param>
	/// <returns>Formatted HRESULT and exception message, or the zero HRESULT when no exception exists.</returns>
	internal static string FormatError(
		Exception? error
	) =>
		error is null ? "HRESULT 0x00000000" : $"HRESULT 0x{error.HResult:X8}: {error.Message}";

	/// <summary>
	/// Determines whether an installed version is unknown.
	/// </summary>
	/// <param name="version">Installed package version.</param>
	/// <returns>True for an empty or unknown installed version; otherwise false.</returns>
	private static bool IsUnknown(
		string version
	) =>
		string.IsNullOrWhiteSpace(
			version) || version.Equals("Unknown",
			StringComparison.OrdinalIgnoreCase
		);
}
