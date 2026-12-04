using System.IO;
using System.Text.Json;
using ProgramUpdateHelper.Models;

namespace ProgramUpdateHelper.Services;

/// <summary>
/// Executes unattended WinGet updates without constructing WPF windows or dialogs.
/// </summary>
internal static class BackgroundUpdateService
{
	/// <summary>
	/// Finds and installs available updates sequentially, using the same exclusive
	/// queue lock and package log rotation as interactive updates.
	/// </summary>
	/// <returns>Zero on success, or one when discovery, installation or logging fails.</returns>
	internal static async Task<int> RunAsync()
	{
		string directory = Path.Combine(
			Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
			"ProgramUpdateHelper"
		);
		string sessionLog = Path.Combine(directory, "Autostart.log");
		string logDirectory = Path.Combine(directory, "Logs");

		try
		{
			Directory.CreateDirectory(directory);

			using var queueLock = new FileStream(
				Path.Combine(directory, "upgrade.lock"),
				FileMode.OpenOrCreate,
				FileAccess.ReadWrite,
				FileShare.None
			);

			File.WriteAllText(sessionLog, string.Empty);
			WriteLog(sessionLog, "Automatic update session started.");

			try
			{
				bool includeUnknown = ReadIncludeUnknown(directory);
				var packages = await WinGetCliFallback.FindUpdatesAsync(includeUnknown);

				WriteLog(sessionLog, $"Loaded {packages.Length} upgradable package(s).");

				if (packages.Length == 0)
				{
					return 0;
				}

				await Task.Run(() => UpdateLogs.Rotate(logDirectory));

				int succeeded = 0;

				foreach (var package in packages)
				{
					if (await UpgradePackageAsync(package, logDirectory, sessionLog))
					{
						succeeded++;
					}
				}

				WriteLog(sessionLog, $"Upgrade queue finished: {succeeded} succeeded, {packages.Length - succeeded} failed.");

				return succeeded == packages.Length ? 0 : 1;
			}
			catch (Exception error)
			{
				WriteLog(sessionLog, $"ERROR: {error}");

				return 1;
			}
			finally
			{
				WriteLog(sessionLog, "Automatic update session ended.");
			}
		}
		catch (Exception error)
		{
			// Do not overwrite another running session's log if the queue lock is unavailable.
			System.Diagnostics.Trace.WriteLine(error);

			return 1;
		}
	}

	/// <summary>
	/// Reads the persisted package filter without loading or modifying window settings.
	/// </summary>
	/// <param name="directory">Application data directory containing settings.json.</param>
	/// <returns>True when upgrades with unknown installed versions are enabled.</returns>
	/// <exception cref="IOException">The settings file cannot be read.</exception>
	/// <exception cref="JsonException">The settings file contains invalid JSON.</exception>
	/// <exception cref="UnauthorizedAccessException">Access to the settings file is denied.</exception>
	private static bool ReadIncludeUnknown(
		string directory
	)
	{
		string path = Path.Combine(directory, "settings.json");

		if (!File.Exists(path))
		{
			return false;
		}

		using var document = JsonDocument.Parse(File.ReadAllText(path));

		return document.RootElement.TryGetProperty("IncludeUnknown", out var value)
			&& value.ValueKind == JsonValueKind.True;
	}

	/// <summary>
	/// Requests a silent installation and preserves both the captured WinGet output
	/// and any vendor installer log under the package identifier.
	/// </summary>
	/// <param name="package">Package selected by WinGet discovery.</param>
	/// <param name="logDirectory">Directory containing package-specific logs.</param>
	/// <param name="sessionLog">Path of the unattended session log.</param>
	/// <returns>True when WinGet reports a successful installation.</returns>
	private static async Task<bool> UpgradePackageAsync(
		PackageUpdate package,
		string logDirectory,
		string sessionLog
	)
	{
		string? logPath = null;

		try
		{
			logPath = UpdateLogs.GetPath(logDirectory, package.Id);
			string header = $"Updating {package.Name} ({package.Id}) from {package.InstalledVersion} to {package.AvailableVersion}.";

			WriteLog(sessionLog, header);
			WriteLog(logPath, header);

			var result = await UpdateLogs.WithInstallerLogAsync(
				logPath,
				path => WinGetCliFallback.UpgradeAsync(package.Id, true, path)
			);

			WriteLog(logPath, result.Output);
			WriteLog(logPath, $"WinGet exit code: {result.ExitCode} (0x{result.ExitCode:X8})");
			WriteLog(sessionLog, result.Success
				? $"Updated {package.Id}."
				: $"ERROR: {package.Id}: {WinGetErrorResolver.Describe(result.ExitCode)}"
			);

			return result.Success;
		}
		catch (Exception error)
		{
			WriteLog(sessionLog, $"ERROR: {package.Id}: {error}");

			if (logPath is not null)
			{
				try
				{
					WriteLog(logPath, $"ERROR: {error}");
				}
				catch (Exception logError) when (logError is IOException or UnauthorizedAccessException)
				{
					WriteLog(sessionLog, $"ERROR: Unable to write package log: {logError.Message}");
				}
			}

			return false;
		}
	}

	/// <summary>
	/// Appends a timestamped message to a persistent log file.
	/// </summary>
	/// <param name="path">Destination log file.</param>
	/// <param name="message">Text to append.</param>
	/// <exception cref="IOException">The log file cannot be written.</exception>
	/// <exception cref="UnauthorizedAccessException">Access to the log file is denied.</exception>
	private static void WriteLog(
		string path,
		string message
	)
	{
		File.AppendAllText(path, $"[{DateTime.Now:O}] {message}{Environment.NewLine}");
	}
}
