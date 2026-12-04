using System.IO;
using System.IO.Compression;
using System.Globalization;

namespace ProgramUpdateHelper.Services;

/// <summary>
/// Manages persistent package logs and their archival before an upgrade queue starts.
/// </summary>
internal static class UpdateLogs
{
	/// <summary>
	/// Maximum number of retained ZIP log archives.
	/// </summary>
	private const int MAX_ARCHIVES = 10;

	/// <summary>
	/// Archives existing package logs before clearing them and retains only the newest configured number of archives.
	/// </summary>
	/// <param name="directory">Directory containing the active package logs.</param>
	/// <exception cref="IOException">The log archive cannot be created, moved or cleaned up.</exception>
	/// <exception cref="UnauthorizedAccessException">The log or archive directory cannot be accessed.</exception>
	internal static void Rotate(
		string directory
	)
	{
		Directory.CreateDirectory(directory);
		string archiveDirectory = Path.Combine(Path.GetDirectoryName(directory)!, "LogArchives");
		Directory.CreateDirectory(archiveDirectory);

		if (Directory.EnumerateFileSystemEntries(directory).Any())
		{
			string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fffffff", CultureInfo.InvariantCulture);
			string archive = Path.Combine(archiveDirectory, $"{stamp}.zip");
			string temporary = archive + ".tmp";

			try
			{
				ZipFile.CreateFromDirectory(
					directory,
					temporary,
					CompressionLevel.Optimal,
					false
				);
				File.Move(temporary, archive);
			}
			finally
			{
				if (File.Exists(temporary))
				{
					File.Delete(temporary);
				}
			}
			Directory.Delete(directory, recursive: true);
			Directory.CreateDirectory(directory);
		}
		foreach (string archive in Directory.EnumerateFiles(archiveDirectory, "*.zip")
			.OrderByDescending(path => Path.GetFileName(path), StringComparer.Ordinal).Skip(MAX_ARCHIVES))
		{
			File.Delete(archive);
		}
	}

	/// <summary>
	/// Builds a package-specific log path after rejecting invalid file names.
	/// </summary>
	/// <param name="directory">Directory containing the active package logs.</param>
	/// <param name="id">WinGet package identifier used for lookup or log naming.</param>
	/// <returns>Full path of the package-specific log file.</returns>
	/// <exception cref="ArgumentException">The package identifier is empty or contains an invalid file-name component.</exception>
	internal static string GetPath(
		string directory,
		string id
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);

		if (id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id is "." or "..")
		{
			throw new ArgumentException("Invalid package ID for log file.", nameof(id));
		}
		return Path.Combine(directory, id + ".log");
	}

	/// <summary>
	/// Runs an installation with a temporary vendor log and appends that log to the persistent package log when present.
	/// </summary>
	/// <param name="logPath">Path where the installer or application writes its log.</param>
	/// <param name="operation">Asynchronous installation operation accepting the temporary installer log path.</param>
	/// <typeparam name="T">Type of the managed value or operation result.</typeparam>
	/// <returns>Result returned by the asynchronous installation operation.</returns>
	/// <exception cref="IOException">The temporary installer log cannot be read, appended or removed.</exception>
	internal static async Task<T> WithInstallerLogAsync<T>(
		string logPath,
		Func<string, Task<T>> operation
	)
	{
		string temporary = Path.Combine(Path.GetTempPath(), $"ProgramUpdateHelper-{Guid.NewGuid():N}.log");

		try
		{
			return await operation(temporary);
		}
		finally
		{
			if (File.Exists(temporary))
			{
				File.AppendAllText(logPath, $"{Environment.NewLine}--- Installer log ---{Environment.NewLine}");
				using (var reader = new StreamReader(temporary))
				using (var writer = File.AppendText(logPath))
				{
					char[] buffer = new char[8192];
					int count;

					while ((count = await reader.ReadAsync(buffer.AsMemory())) > 0)
					{
						await writer.WriteAsync(buffer.AsMemory(0, count));
					}
					await writer.WriteLineAsync();
				}
				File.Delete(temporary);
			}
		}
	}
}
