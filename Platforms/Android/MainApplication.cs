using Android.App;
using Android.Runtime;

namespace CollectionViewUnboundCellsRepro;

[Application]
public class MainApplication : MauiApplication
{
	public MainApplication(IntPtr handle, JniHandleOwnership ownership)
		: base(handle, ownership)
	{
	}

	public override void OnCreate()
	{
		LoadOptionsFromSystemProperties();
		base.OnCreate();
	}

	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

	/// <summary>
	/// run-android.sh sets the options as system properties (adb shell setprop debug.cvcells.mode fix ...):
	/// expose them as REPRO_* environment variables, like SIMCTL_CHILD_REPRO_* does on iOS. Intent extras are not used:
	/// System UI may relaunch the activity without them right after the app is installed.
	/// </summary>
	static void LoadOptionsFromSystemProperties()
	{
		foreach (var option in new[] { "AUTORUN", "MODE", "SCENARIOS", "IDLE" })
		{
			try
			{
				using var process = Java.Lang.Runtime.GetRuntime()!.Exec(["getprop", $"debug.cvcells.{option.ToLowerInvariant()}"])!;
				using var reader = new StreamReader(process.InputStream!);
				if (reader.ReadToEnd().Trim() is { Length: > 0 } value)
					Environment.SetEnvironmentVariable($"REPRO_{option}", value);
			}
			catch (Exception ex)
			{
				Console.WriteLine($"[REPRO] cannot read debug.cvcells.{option.ToLowerInvariant()}: {ex.Message}");
			}
		}
	}
}
