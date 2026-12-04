namespace ProgramUpdateHelper.Services;

/// <summary>
/// Maps numeric WinGet exit codes to language-independent diagnostics.
/// </summary>
internal static class WinGetErrorResolver
{
	/// <summary>
	/// WinGet exit code indicating that no matching package was found.
	/// </summary>
	private const int NO_APPLICATIONS_FOUND = unchecked((int)0x8A150014);

	/// <summary>
	/// WinGet exit code indicating that no applicable upgrade was found.
	/// </summary>
	private const int UPDATE_NOT_APPLICABLE = unchecked((int)0x8A15002B);

	/// <summary>
	/// Recognizes output or exit codes indicating that no upgrades are available.
	/// </summary>
	/// <param name="exitCode">WinGet process exit code, not the vendor installer exit code.</param>
	/// <returns>True when the exit code or output indicates that no upgrades are available.</returns>
	internal static bool IsNoUpdates(
		int exitCode
	) => exitCode is NO_APPLICATIONS_FOUND or UPDATE_NOT_APPLICABLE;

	/// <summary>
	/// Maps the WinGet process exit code to an English diagnostic including its numeric representations.
	/// </summary>
	/// <param name="exitCode">WinGet process exit code, not the vendor installer exit code.</param>
	/// <returns>English diagnostic including the decimal and hexadecimal process code.</returns>
	internal static string Describe(
		int exitCode
	)
	{
		// Source: microsoft/winget-cli, AppInstallerErrors.h and returnCodes.md.
		string description = exitCode switch
		{
			0 => "Operation completed successfully.",
			unchecked((int)0x8A150010) => "No installer is compatible with the current system.",
			unchecked((int)0x8A150011) => "The installer hash does not match the manifest.",
			NO_APPLICATIONS_FOUND => "No matching package was found.",
			unchecked((int)0x8A150015) => "No package sources are configured.",
			unchecked((int)0x8A150016) => "Multiple matching packages were found.",
			unchecked((int)0x8A150019) => "Administrator privileges are required.",
			UPDATE_NOT_APPLICABLE => "No applicable upgrade was found.",
			unchecked((int)0x8A15002D) => "The installer security check failed.",
			unchecked((int)0x8A15002E) => "The downloaded file size does not match the expected size.",
			unchecked((int)0x8A15003A) => "The operation was blocked by policy.",
			unchecked((int)0x8A150041) => "Package agreements were not accepted.",
			_ => "WinGet could not complete the operation. Check the captured output and installer logs for details."
		};

		return $"{description} (WinGet exit code {exitCode}, 0x{exitCode:X8})";
	}
}
