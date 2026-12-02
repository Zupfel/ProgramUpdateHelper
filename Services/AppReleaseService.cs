using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.IO;

namespace ProgramUpdateHelper.Services;

/// <summary>Reads the latest stable release from the public GitHub repository.</summary>
internal static class AppReleaseService
{
	private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(15) };
	private const string RELEASES_URL = "https://api.github.com/repos/Zupfel/ProgramUpdateHelper/releases/latest";

	/// <summary>Describes the installed and published versions and the release page.</summary>
	internal sealed record ReleaseInfo(Version Current, Version Latest, Uri Url);

	/// <summary>Returns release information, or null when no stable release exists.</summary>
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
		Version current = Assembly.GetExecutingAssembly().GetName().Version ?? throw new InvalidDataException("Missing application version.");
		var url = new Uri(root.GetProperty("html_url").GetString() ?? string.Empty);
		if (url.Scheme != Uri.UriSchemeHttps || url.Host != "github.com" || !url.AbsolutePath.StartsWith("/Zupfel/ProgramUpdateHelper/releases/", StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidDataException("Unexpected release URL.");
		}
		return new ReleaseInfo(Normalize(current), Normalize(latest), url);
	}

	/// <summary>Normalizes missing version components for numeric comparison.</summary>
	private static Version Normalize(Version version) => new(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));
}
