using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace ProgramUpdateHelper.Services;

/// <summary>
/// Registers a per-user Windows logon task that runs unattended package updates.
/// </summary>
internal static class AutostartService
{
	/// <summary>
	/// Command-line switch identifying an unattended update session.
	/// </summary>
	internal const string AUTOSTART_ARGUMENT = "--autostart";

	/// <summary>
	/// HRESULT returned when the scheduled task does not exist.
	/// </summary>
	private const int TASK_NOT_FOUND = unchecked((int)0x80070002);

	/// <summary>
	/// Returns the task name scoped to the current Windows user.
	/// </summary>
	/// <returns>The unique scheduled task name.</returns>
	private static string GetTaskName()
	{
		using var identity = WindowsIdentity.GetCurrent();

		return $"ProgramUpdateHelper-{identity.User?.Value ?? throw new InvalidOperationException("Missing user SID.")}";
	}

	/// <summary>
	/// Connects to the local Windows Task Scheduler service.
	/// </summary>
	/// <returns>The connected automation service.</returns>
	/// <exception cref="COMException">The scheduler service is unavailable.</exception>
	private static dynamic Connect()
	{
		var type = Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!;
		dynamic service = Activator.CreateInstance(type)!;

		service.Connect(null, null, null, null);

		return service;
	}

	/// <summary>
	/// Reads the actual registration state instead of relying on saved preferences.
	/// </summary>
	/// <returns>True when the current user's task exists and is enabled.</returns>
	/// <exception cref="COMException">The task state cannot be queried.</exception>
	internal static bool IsEnabled()
	{
		dynamic service = Connect();
		dynamic folder = service.GetFolder("\\");

		// Enumerate registered tasks so a missing task is not treated as a COM failure.
		dynamic tasks = folder.GetTasks(1); // TASK_ENUM_HIDDEN
		string name = GetTaskName();
		int count = tasks.Count;

		for (int index = 1; index <= count; index++)
		{
			dynamic task = tasks.Item[index];

			if (string.Equals((string)task.Name, name, StringComparison.OrdinalIgnoreCase))
			{
				return (bool)task.Enabled;
			}
		}

		return false;
	}

	/// <summary>
	/// Creates or removes the current user's logon task without storing credentials.
	/// </summary>
	/// <param name="enabled">Whether automatic updates should run after logon.</param>
	/// <exception cref="COMException">Windows rejects the task registration or deletion.</exception>
	/// <exception cref="InvalidOperationException">The executable or user identity cannot be resolved.</exception>
	internal static void SetEnabled(
		bool enabled
	)
	{
		dynamic service = Connect();
		dynamic folder = service.GetFolder("\\");
		string name = GetTaskName();

		if (!enabled)
		{
			try
			{
				folder.DeleteTask(name, 0);
			}
			catch (COMException error) when (error.HResult == TASK_NOT_FOUND)
			{
				// Removing a task that no longer exists is already successful.
			}

			return;
		}

		string executable = Environment.ProcessPath ?? throw new InvalidOperationException("Missing executable path.");
		using var identity = WindowsIdentity.GetCurrent();
		string user = identity.User?.Value ?? throw new InvalidOperationException("Missing user SID.");
		dynamic definition = service.NewTask(0);

		definition.RegistrationInfo.Description = "Automatically installs available WinGet package updates after user logon.";
		definition.Principal.UserId = user;
		definition.Principal.LogonType = 3; // TASK_LOGON_INTERACTIVE_TOKEN
		definition.Principal.RunLevel = 0; // TASK_RUNLEVEL_LUA: no automatic elevation.
		definition.Settings.Enabled = true;
		definition.Settings.MultipleInstances = 2; // TASK_INSTANCES_IGNORE_NEW
		definition.Settings.DisallowStartIfOnBatteries = false;
		definition.Settings.StopIfGoingOnBatteries = false;
		definition.Settings.ExecutionTimeLimit = "PT0S";

		dynamic trigger = definition.Triggers.Create(9); // TASK_TRIGGER_LOGON
		trigger.UserId = user;
		trigger.Delay = "PT30S";
		trigger.Enabled = true;

		dynamic action = definition.Actions.Create(0); // TASK_ACTION_EXEC
		action.Path = executable;
		action.Arguments = AUTOSTART_ARGUMENT;
		action.WorkingDirectory = Path.GetDirectoryName(executable)!;

		folder.RegisterTaskDefinition(
			name,
			definition,
			6, // TASK_CREATE_OR_UPDATE
			user,
			null,
			3,
			null
		);
	}
}
