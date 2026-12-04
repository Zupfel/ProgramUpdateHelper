using System.Windows;
using ProgramUpdateHelper.Services;
using ProgramUpdateHelper.Views;

namespace ProgramUpdateHelper;

/// <summary>
/// Selects the interactive or unattended application startup path.
/// </summary>
public partial class App : Application
{
	/// <summary>
	/// Starts the main window only for interactive sessions. Unattended sessions
	/// execute the update service without constructing any window.
	/// </summary>
	/// <param name="e">Startup arguments supplied by Windows.</param>
	protected override async void OnStartup(
		StartupEventArgs e
	)
	{
		base.OnStartup(e);

		if (e.Args.Contains(AutostartService.AUTOSTART_ARGUMENT, StringComparer.OrdinalIgnoreCase))
		{
			ShutdownMode = ShutdownMode.OnExplicitShutdown;

			int exitCode = 1;

			try
			{
				exitCode = await BackgroundUpdateService.RunAsync();
			}
			catch (Exception error)
			{
				System.Diagnostics.Trace.WriteLine(error);
			}
			finally
			{
				Shutdown(exitCode);
			}

			return;
		}

		MainWindow = new MainWindow();
		MainWindow.Show();
	}
}
