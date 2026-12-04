using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using ProgramUpdateHelper.Models;

namespace ProgramUpdateHelper.Services;

/// <summary>
/// Executes the WinGet CLI without a shell when the direct API is unavailable.
/// </summary>
internal static class WinGetCliFallback
{
	/// <summary>
	/// Caches the asynchronous capability check for the optional WinGet output locale argument.
	/// </summary>
	private static readonly Lazy<Task<bool>> SupportsOutputLocale = new(async () =>
	{
		var help = await ExecuteProcessAsync(["upgrade", "--help"]);

		return help.ExitCode == 0 && help.Output.Contains("--output-locale", StringComparison.Ordinal);
	});

	/// <summary>
	/// Matches ANSI terminal control sequences in CLI output.
	/// </summary>
	private static readonly Regex Ansi = new(
		@"\x1B\[[0-9;]*[A-Za-z]",
		RegexOptions.Compiled
	);

	/// <summary>
	/// Matches the header separator in the WinGet package table.
	/// </summary>
	private static readonly Regex Separator = new(
		@"^\s*[-─]{4,}",
		RegexOptions.Compiled
	);

	/// <summary>
	/// Retrieves available package upgrades.
	/// </summary>
	/// <param name="includeUnknown">Whether to include packages with unknown installed versions.</param>
	/// <returns>Task producing the available package upgrades.</returns>
	/// <exception cref="InvalidOperationException">WinGet cannot retrieve the available package upgrades.</exception>
	internal static async Task<PackageUpdate[]> FindUpdatesAsync(
		bool includeUnknown
	)
	{
		var args = new List<string>
		{
			"upgrade",
			"--accept-source-agreements",
			"--disable-interactivity"
		};

		if (includeUnknown)
		{
			args.Add("--include-unknown");
		}

		var output = await ExecuteAsync(args);

		if (WinGetErrorResolver.IsNoUpdates(output.ExitCode))
		{
			return [];
		}

		if (output.ExitCode != 0)
		{
			throw new InvalidOperationException(
				$"{WinGetErrorResolver.Describe(output.ExitCode)}: {output.Output.Trim()}"
			);
		}

		return ParseUpgrades(output.Output);
	}

	/// <summary>
	/// Starts an upgrade for the specified package.
	/// </summary>
	/// <param name="id">Identifier of the package to upgrade.</param>
	/// <param name="silent">Whether to request silent installation.</param>
	/// <param name="logPath">Path where the installer or application writes its log.</param>
	/// <returns>Task producing the success flag, captured console output and process exit code.</returns>
	internal static async Task<(bool Success, string Output, int ExitCode)> UpgradeAsync(
		string id,
		bool silent,
		string logPath
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);

		var args = new List<string>
		{
			"upgrade",
			"--id",
			id,
			"--exact",
			"--log",
			logPath,
			"--accept-source-agreements",
			"--accept-package-agreements",
			"--disable-interactivity"
		};

		if (silent)
		{
			args.Add("--silent");
		}

		var output = await ExecuteAsync(args);

		return (output.ExitCode == 0, output.Output.Trim(), output.ExitCode);
	}

	/// <summary>
	/// Recognizes output or exit codes indicating that no upgrades are available.
	/// </summary>
	/// <param name="output">Captured WinGet console output.</param>
	/// <returns>True when the exit code or output indicates that no upgrades are available.</returns>
	private static bool IsNoUpdates(
		string output
	) => output.Contains("No applicable upgrade", StringComparison.OrdinalIgnoreCase)
		|| output.Contains("No installed package found matching input criteria", StringComparison.OrdinalIgnoreCase)
		|| output.Contains("Keine installierten Pakete", StringComparison.OrdinalIgnoreCase)
		|| output.Contains("Keine anwendbaren Updates", StringComparison.OrdinalIgnoreCase)
		|| output.Contains("Keine verfügbaren Aktualisierungen", StringComparison.OrdinalIgnoreCase)
		|| output.Contains("Es wurde kein installiertes Paket gefunden", StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// Parses a WinGet upgrade table into package update objects.
	/// </summary>
	/// <param name="output">Captured WinGet console output.</param>
	/// <returns>Package updates extracted from the CLI table, ordered by display name.</returns>
	/// <exception cref="FormatException">The WinGet table header or required columns cannot be recognized.</exception>
	private static PackageUpdate[] ParseUpgrades(
		string output
	)
	{
		var lines = Ansi.Replace(output.Replace("\r", ""), "").Split('\n').Select(x => x.TrimEnd()).ToArray();

		int headerIndex = Array.FindIndex(
			lines,
			line =>
				line.Contains("Name", StringComparison.OrdinalIgnoreCase)
				&& (line.Contains("Id", StringComparison.OrdinalIgnoreCase) || line.Contains("Kennung", StringComparison.OrdinalIgnoreCase))
				&& (line.Contains("Version", StringComparison.OrdinalIgnoreCase))
		);

		if (headerIndex < 0)
		{
			if (IsNoUpdates(output))
			{
				return [];
			}

			throw new FormatException(
				$"WinGet CLI did not return a recognizable upgrades table. Update Windows App Installer to a version supporting --output-locale. Output: {output.Trim()}"
			);
		}

		int separatorIndex = headerIndex + 1;

		if (separatorIndex >= lines.Length || !Separator.IsMatch(lines[separatorIndex]))
		{
			throw new FormatException(
				"WinGet CLI upgrades table is missing its separator row."
			);
		}

		var header = lines[headerIndex];

		var positions = Regex.Matches(
				header,
				@"(?<!\S)(?:Name|Id|Kennung|Version|Available|Verfügbar|Verfuegbar|Source|Quelle)(?=\s|$)",
				RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
		)
			.Cast<Match>()
			.Select(m => (m.Index, m.Value))
			.ToList();

		int idColumn = positions.FindIndex(p => p.Item2.Equals("Id", StringComparison.OrdinalIgnoreCase) || p.Item2.Equals("Kennung", StringComparison.OrdinalIgnoreCase));

		int versionColumn = positions.FindIndex(p => p.Item2.Equals("Version", StringComparison.OrdinalIgnoreCase));

		int availableColumn = positions.FindIndex(
			p => p.Item2.Equals("Available", StringComparison.OrdinalIgnoreCase)
			|| p.Item2.Equals("Verfügbar", StringComparison.OrdinalIgnoreCase)
			|| p.Item2.Equals("Verfuegbar", StringComparison.OrdinalIgnoreCase)
		);

		int sourceColumn = positions.FindIndex(
			p => p.Item2.Equals("Source", StringComparison.OrdinalIgnoreCase)
			|| p.Item2.Equals("Quelle", StringComparison.OrdinalIgnoreCase)
		);

		if (idColumn < 0 || versionColumn < 0 || availableColumn < 0)
		{
			throw new FormatException("Unrecognized WinGet CLI table columns: " + header);
		}

		var updates = new List<PackageUpdate>();

		for (int i = separatorIndex + 1; i < lines.Length; i++)
		{
			var line = lines[i];

			if (
				string.IsNullOrWhiteSpace(line)
				|| (
					line.Contains("upgrade", StringComparison.OrdinalIgnoreCase)
					&& line.Contains("available", StringComparison.OrdinalIgnoreCase)
				)
			 )
			{
				break;
			}

			// Extracts the trimmed value at a detected table column position from the current row.
			string Cell(
				int column
			)
			{
				if (column < 0)
				{
					return string.Empty;
				}

				int start = positions[column].Item1;

				if (line.Length <= start)
				{
					return string.Empty;
				}

				int end = column + 1 < positions.Count ? Math.Min(line.Length, positions[column + 1].Item1) : line.Length;

				return line[start..Math.Max(start, end)].Trim();
			}

			var id = Cell(idColumn);

			var available = Cell(availableColumn);

			if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(available))
			{
				break;
			}

			updates.Add(
				new PackageUpdate(
					Cell(0),
					id,
					Cell(versionColumn),
					available,
					Cell(sourceColumn)
				)
			);
		}

		return updates.OrderBy(
			update => update.Name,
			StringComparer.CurrentCultureIgnoreCase
		)
			.ToArray();
	}

	/// <summary>
	/// Executes WinGet without a shell and captures standard output and error.
	/// </summary>
	/// <param name="arguments">Individual WinGet command-line arguments.</param>
	/// <returns>Task producing the WinGet exit code and combined output.</returns>
	private static async Task<(int ExitCode, string Output)> ExecuteAsync(
		IEnumerable<string> arguments
	)
	{
		var args = arguments.ToList();

		if (await SupportsOutputLocale.Value)
		{
			args.Add("--output-locale");
			args.Add("en-US");
		}

		return await ExecuteProcessAsync(args);
	}

	/// <summary>
	/// Starts WinGet directly without automatic locale arguments and captures both output streams.
	/// </summary>
	/// <param name="arguments">Individual command-line arguments passed directly to WinGet.</param>
	/// <returns>Task producing the process exit code and combined standard output and error.</returns>
	/// <exception cref="InvalidOperationException">WinGet cannot be started.</exception>
	private static async Task<(int ExitCode, string Output)> ExecuteProcessAsync(
		IEnumerable<string> arguments
	)
	{
		using var process = new Process();

		process.StartInfo = new ProcessStartInfo("winget.exe")
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8
		};

		foreach (string argument in arguments)
		{
			process.StartInfo.ArgumentList.Add(argument);
		}

		try
		{
			if (!process.Start())
			{
				throw new InvalidOperationException(
					"WinGet CLI process failed to start."
				);
			}
		}
		catch (System.ComponentModel.Win32Exception error)
		{
			throw new InvalidOperationException(
				"WinGet CLI was not found. Install or repair Windows App Installer.",
				error
			);
		}

		var stdout = process.StandardOutput.ReadToEndAsync();
		var stderr = process.StandardError.ReadToEndAsync();

		await process.WaitForExitAsync();

		string result = (await stdout) + "\n" + (await stderr);

		return (process.ExitCode, result);
	}
}
