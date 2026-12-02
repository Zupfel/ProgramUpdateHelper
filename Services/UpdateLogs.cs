using System.IO;
using System.IO.Compression;
using System.Globalization;

namespace ProgramUpdateHelper.Services;

/// <summary>Verwaltet Paketprotokolle und deren Archivierung vor einem Update-Durchlauf.</summary>
internal static class UpdateLogs
{
	private const int MAX_ARCHIVES = 10;

	/// <summary>Erstellt ein Archiv, bevor vorhandene Protokolle gelöscht werden.</summary>
	internal static void Rotate(string directory)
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
				ZipFile.CreateFromDirectory(directory, temporary, CompressionLevel.Optimal, false);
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

	/// <summary>Liefert den Dateinamen der Paket-ID; ungültige Dateinamen werden abgelehnt.</summary>
	internal static string GetPath(string directory, string id)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		if (id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id is "." or "..")
		{
			throw new ArgumentException("Invalid package ID for log file.", nameof(id));
		}
		return Path.Combine(directory, id + ".log");
	}

	/// <summary>Übernimmt optionale Herstellerprotokolle in das dauerhafte Paketprotokoll.</summary>
	internal static async Task<T> WithInstallerLogAsync<T>(string logPath, Func<string, Task<T>> operation)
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
