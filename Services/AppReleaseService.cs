using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.IO;

namespace ProgramUpdateHelper.Services;

/// <summary>
/// Reads the latest stable release from the public GitHub repository.
/// </summary>
internal static class AppReleaseService
{
	/// <summary>
	/// Shared HTTP client with a fifteen-second request timeout.
	/// </summary>
	private static readonly HttpClient Client = new()
	{
		Timeout = TimeSpan.FromSeconds(15)
	};

	/// <summary>
	/// GitHub API endpoint for the latest stable application release.
	/// </summary>
	private const string RELEASES_URL = "https://api.github.com/repos/Zupfel/ProgramUpdateHelper/releases/latest";

	/// <summary>
	/// Describes the installed and published versions and the release page.
	/// </summary>
	/// <param name="Current">Normalized installed application version.</param>
	/// <param name="Latest">Normalized version published on GitHub.</param>
	/// <param name="Url">Validated HTTPS address of the GitHub release page.</param>
	internal sealed record ReleaseInfo(
		Version Current,
		Version Latest,
		Uri Url
	);

	/// <summary>
	/// Queries the latest stable GitHub release, validates its URL and compares normalized release versions.
	/// </summary>
	/// <returns>Task producing release information, or null if GitHub returns not found.</returns>
	/// <exception cref="HttpRequestException">GitHub returns an unsuccessful HTTP response other than not found, or the request fails.</exception>
	/// <exception cref="InvalidDataException">The published version, installed version or release URL is invalid.</exception>
	/// <exception cref="JsonException">The response is not valid JSON.</exception>
	internal static async Task<ReleaseInfo?> CheckAsync()
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, RELEASES_URL);

		request.Headers.UserAgent.ParseAdd("ProgramUpdateHelper/1.0");
		request.Headers.Accept.ParseAdd("application/vnd.github+json");
		request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");

		using var response = await Client.SendAsync(request).ConfigureAwait(false);

		if (response.StatusCode == HttpStatusCode.NotFound)
		{
			return null;
		}

		response.EnsureSuccessStatusCode();

		using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
		using var json = await JsonDocument.ParseAsync(stream).ConfigureAwait(false);

		var root = json.RootElement;
		string tag = root.GetProperty("tag_name").GetString() ?? string.Empty;

		if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest))
		{
			throw new InvalidDataException($"Unsupported release version: {tag}");
		}

		var assembly = Assembly.GetExecutingAssembly();
		string? informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
			.InformationalVersion.Split('+')[0];
		Version current = Version.TryParse(informationalVersion, out var installed)
			? installed
			: assembly.GetName().Version ?? throw new InvalidDataException("Missing application version.");
		var url = new Uri(root.GetProperty("html_url").GetString() ?? string.Empty);

		if (
			url.Scheme != Uri.UriSchemeHttps
			|| url.Host != "github.com"
			|| !url.AbsolutePath.StartsWith("/Zupfel/ProgramUpdateHelper/releases/", StringComparison.OrdinalIgnoreCase)
		)
		{
			throw new InvalidDataException("Unexpected release URL.");
		}

		return new ReleaseInfo(Normalize(current), Normalize(latest), url);
	}

	/// <summary>
	/// Normalizes the version to three numeric components for release comparison.
	/// </summary>
	/// <param name="version">Version to inspect or normalize.</param>
	/// <returns>Version containing major, minor and nonnegative build components.</returns>
	private static Version Normalize(
		Version version
	) => new(version.Major, version.Minor, Math.Max(0, version.Build));
}