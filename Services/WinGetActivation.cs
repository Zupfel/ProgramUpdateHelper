using System.Runtime.InteropServices;
using Microsoft.Management.Deployment;
using WinRT;

namespace ProgramUpdateHelper.Services;

/// <summary>Creates WinGet COM/WinRT objects and manages native activation resources.</summary>
internal static class WinGetActivation
{
	/// <summary>Win32 or COM constant LOCAL_SERVER.</summary>
	private const uint LOCAL_SERVER = 0x4;

	/// <summary>Win32 or COM constant NO_CODE_DOWNLOAD.</summary>
	private const uint NO_CODE_DOWNLOAD = 0x400;

	/// <summary>Win32 or COM constant ALLOW_LOWER_TRUST_REGISTRATION.</summary>
	private const uint ALLOW_LOWER_TRUST_REGISTRATION = 0x04000000;

	/// <summary>Identifies a Windows HRESULT returned during COM activation.</summary>
	private const int CLASS_NOT_REGISTERED = unchecked((int)0x80040154);

	/// <summary>Win32 or COM constant ERROR_INSUFFICIENT_BUFFER.</summary>
	private const int ERROR_INSUFFICIENT_BUFFER = 122;

	/// <summary>Win32 or COM constant APPMODEL_ERROR_NO_PACKAGE.</summary>
	private const int APPMODEL_ERROR_NO_PACKAGE = 15700;

	/// <summary>Identifies a Windows HRESULT returned during COM activation.</summary>
	private const int HRESULT_NO_PACKAGE_IDENTITY = unchecked((int)0x80073D54);

	/// <summary>Identifies the WinGet COM class or interface used during activation.</summary>
	private static readonly Guid PackageManagerClass = new("C53A4F16-787E-42A4-B304-29EFFB4BF597");

	/// <summary>Identifies the WinGet COM class or interface used during activation.</summary>
	private static readonly Guid PackageManagerInterface = new("B375E3B9-F2E0-5C93-87A7-B67497F7E593");

	/// <summary>Identifies the WinGet COM class or interface used during activation.</summary>
	private static readonly Guid CatalogOptionsClass = new("526534B8-7E46-47C8-8416-B1685C327D37");

	/// <summary>Identifies the WinGet COM class or interface used during activation.</summary>
	private static readonly Guid CatalogOptionsInterface = new("21ABAA76-089D-51C5-A745-C85EEFE70116");

	/// <summary>Identifies the WinGet COM class or interface used during activation.</summary>
	private static readonly Guid FindOptionsClass = new("572DED96-9C60-4526-8F92-EE7D91D38C1A");

	/// <summary>Identifies the WinGet COM class or interface used during activation.</summary>
	private static readonly Guid FindOptionsInterface = new("A5270EDD-7DA7-57A3-BACE-F2593553561F");

	/// <summary>Identifies the WinGet COM class or interface used during activation.</summary>
	private static readonly Guid InstallOptionsClass = new("1095F097-EB96-453B-B4E6-1613637F3B14");

	/// <summary>Identifies the WinGet COM class or interface used during activation.</summary>
	private static readonly Guid InstallOptionsInterface = new("6EE9DB69-AB48-5E72-A474-33A924CD23B3");

	/// <summary>Checks whether the current Windows process has a package identity.</summary>
	/// <returns>The result of this operation.</returns>
	internal static bool HasPackageIdentity()
	{
		uint bufferLength = 0;
		int result = GetCurrentPackageFullName(
			ref bufferLength,
			IntPtr.Zero
		);

		return result switch
		{
			0 or ERROR_INSUFFICIENT_BUFFER => true,
			APPMODEL_ERROR_NO_PACKAGE => false,
			_ => throw new System.ComponentModel.Win32Exception(
				result,
				$"Unable to determine process package identity (Win32 error {result})."
			)
		};
	}

	/// <summary>Creates the WinGet package manager COM instance.</summary>
	internal static PackageManager CreatePackageManager() =>
		Create<PackageManager>(
			PackageManagerClass,
			PackageManagerInterface,
			allowForegroundWindow: true
		);

	/// <summary>Creates options for the package catalog.</summary>
	internal static CreateCompositePackageCatalogOptions CreateCatalogOptions() =>
		Create<CreateCompositePackageCatalogOptions>(
			CatalogOptionsClass,
			CatalogOptionsInterface
		);

	/// <summary>Creates options for the package lookup.</summary>
	internal static FindPackagesOptions CreateFindOptions() =>
		Create<FindPackagesOptions>(
			FindOptionsClass,
			FindOptionsInterface
		);

	/// <summary>Creates options for the package installation.</summary>
	internal static InstallOptions CreateInstallOptions() =>
		Create<InstallOptions>(
			InstallOptionsClass,
			InstallOptionsInterface
		);

	/// <summary>Activates the requested COM class and safely releases the native interface pointer.</summary>
	/// <param name="classId">COM class identifier.</param>
	/// <param name="interfaceId">COM interface identifier.</param>
	/// <param name="allowForegroundWindow">Whether installer windows may come to the foreground.</param>
	/// <returns>The result of this operation.</returns>
	private static T Create<T>(
		in Guid classId,
		in Guid interfaceId,
		bool allowForegroundWindow = false
	)
		where T : class
	{
		int result = CoCreateInstance(
			in classId,
			IntPtr.Zero,
			LOCAL_SERVER | NO_CODE_DOWNLOAD,
			in interfaceId,
			out IntPtr pointer
		);

		if (result == CLASS_NOT_REGISTERED)
		{
			result = CoCreateInstance(
				in classId,
				IntPtr.Zero,
				LOCAL_SERVER | NO_CODE_DOWNLOAD | ALLOW_LOWER_TRUST_REGISTRATION,
				in interfaceId,
				out pointer
			);
		}

		if (result == CLASS_NOT_REGISTERED)
		{
			throw new COMException(
				"WinGet API is not registered for this user. Install or repair Windows App Installer and start ProgramUpdateHelper without elevation.",
				result
			);
		}

		if (result == HRESULT_NO_PACKAGE_IDENTITY)
		{
			throw new COMException(
				"WinGet COM activation requires a process with package identity. Use the WinGet CLI for unpackaged applications.",
				result
			);
		}

		if (result < 0)
		{
			if (pointer != IntPtr.Zero)
			{
				Marshal.Release(pointer);
			}

			Marshal.ThrowExceptionForHR(result);
		}

		if (pointer == IntPtr.Zero)
		{
			throw new COMException(
				"WinGet COM activation returned a null interface pointer."
			);
		}

		try
		{
			if (allowForegroundWindow)
			{
				_ = CoAllowSetForegroundWindow(
					pointer,
					IntPtr.Zero
				);
			}

			return MarshalInterface<T>.FromAbi(pointer);
		}
		finally
		{
			Marshal.Release(pointer);
		}
	}

	/// <summary>Maintains a COM multi-threaded apartment usage reference.</summary>
	internal sealed class MtaScope : IDisposable
	{
		/// <summary>Native COM MTA usage cookie.</summary>
		private IntPtr _cookie;

		/// <summary>Initializes a MtaScope instance.</summary>
		internal MtaScope()
		{
			Marshal.ThrowExceptionForHR(
				CoIncrementMTAUsage(out _cookie)
			);
		}

		/// <summary>Releases native COM MTA resources.</summary>
		public void Dispose()
		{
			if (_cookie != IntPtr.Zero)
			{
				_ = CoDecrementMTAUsage(_cookie);

				_cookie = IntPtr.Zero;
			}
		}
	}

	/// <summary>Queries the native package identity assigned to this process.</summary>
	/// <param name="packageFullNameLength">Input parameter packageFullNameLength.</param>
	/// <param name="packageFullName">Input parameter packageFullName.</param>
	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
	private static extern int GetCurrentPackageFullName(
		ref uint packageFullNameLength,
		IntPtr packageFullName
	);

	/// <summary>Increments the native COM MTA usage reference count.</summary>
	/// <param name="cookie">Input parameter cookie.</param>
	[DllImport("ole32.dll", ExactSpelling = true)]
	private static extern int CoIncrementMTAUsage(
		out IntPtr cookie
	);

	/// <summary>Decrements the native COM MTA usage reference count.</summary>
	/// <param name="cookie">Input parameter cookie.</param>
	[DllImport("ole32.dll", ExactSpelling = true)]
	private static extern int CoDecrementMTAUsage(
		IntPtr cookie
	);

	/// <summary>Activates a Windows COM class with the specified activation context.</summary>
	/// <param name="classId">COM class identifier.</param>
	/// <param name="outer">Input parameter outer.</param>
	/// <param name="context">Input parameter context.</param>
	/// <param name="interfaceId">COM interface identifier.</param>
	/// <param name="instance">Input parameter instance.</param>
	[DllImport("ole32.dll", ExactSpelling = true)]
	private static extern int CoCreateInstance(
		in Guid classId,
		IntPtr outer,
		uint context,
		in Guid interfaceId,
		out IntPtr instance
	);

	/// <summary>Grants the COM server permission to display foreground windows.</summary>
	/// <param name="instance">Input parameter instance.</param>
	/// <param name="reserved">Input parameter reserved.</param>
	[DllImport("ole32.dll", ExactSpelling = true)]
	private static extern int CoAllowSetForegroundWindow(
		IntPtr instance,
		IntPtr reserved
	);
}