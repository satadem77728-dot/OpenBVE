using System;
using System.Reflection;
using System.Runtime.InteropServices;
#if !ANDROID
using System.Windows.Forms;
#endif
using OpenBve.Graphics;
using OpenBve.Input;
using OpenBveApi;
using OpenTK;
using OpenBveApi.FileSystem;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using RouteManager2;
using System.Diagnostics;
using Control = OpenBveApi.Interface.Control;

namespace OpenBve {
	internal static partial class Program {
#pragma warning disable IDE1006
#if !ANDROID
		[DllImport("libc")]
		private static extern uint getuid();

		[DllImport("libc")]
		private static extern uint geteuid();

		[DllImport("user32.dll")]
		private static extern bool SetProcessDPIAware();
#endif
#pragma warning restore IDE1006

		internal static ImageFileMachine CurrentCPUArchitecture;
		internal static Host CurrentHost;
		internal static FileSystem FileSystem;
		internal static string RestartArguments;
		internal static JoystickManager Joysticks;
		internal static NewRenderer Renderer;
		internal static Sounds Sounds;
		internal static CurrentRoute CurrentRoute;
		internal static TrainManager TrainManager;

#if ANDROID
		public static void StartAndroid(string[] args) {
			Main(args);
		}
#else
		[STAThread]
#endif
		private static void Main(string[] args) {
			CurrentHost = new Host();
			try
			{
				FileSystem = FileSystem.FromCommandLineArgs(args, CurrentHost);
				FileSystem.CreateFileSystem();
				Interface.LoadOptions();
			}
			catch { }

			var options = new ToolkitOptions();
#if ANDROID
			options.Backend = PlatformBackend.PreferNative;
#else
			if (CurrentHost.Platform == HostPlatform.FreeBSD)
			{
				options.Backend = PlatformBackend.Default;
			}
			else if (Interface.CurrentOptions.PreferNativeBackend)
			{
				options.Backend = PlatformBackend.PreferNative;
			}
#endif
			Toolkit.Init(options);

#if !ANDROID
			Application.ThreadException += (CrashHandler.UIThreadException);
			Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
#endif
			AppDomain.CurrentDomain.UnhandledException += (CrashHandler.CurrentDomain_UnhandledException);

			typeof(object).Module.GetPEKind(out PortableExecutableKinds _, out CurrentCPUArchitecture);

			LaunchParameters result = CommandLine.ParseArguments(args);

#if ANDROID
			// Android tidak mendukung WinForms, langsung gunakan Menu Utama OpenGL 3D
			result.ExperimentalGLMenu = true;
#else
			try
			{
				Application.EnableVisualStyles();
				Application.SetCompatibleTextRenderingDefault(false);
			}
			catch (Exception ex)
			{
				if (ex is TypeInitializationException)
				{
					result.ExperimentalGLMenu = true;
				}
			}
#endif

			if (IntPtr.Size == 4)
			{
				Joysticks = new JoystickManager32();
			}
			else
			{
				Joysticks = new JoystickManager64();
			}

#if !ANDROID
			if (CurrentHost.Platform == HostPlatform.FreeBSD)
			{
				Joysticks.RefreshJoysticks();
			}
#endif

			try {
				FileSystem = FileSystem.FromCommandLineArgs(args, CurrentHost);
				FileSystem.CreateFileSystem();
			} catch (Exception ex) {
				Program.ShowMessageBox(Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"errors","filesystem_invalid"}) + Environment.NewLine + Environment.NewLine + ex.Message, Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"program","title"}));
				return;
			}

			Renderer = new NewRenderer(CurrentHost, Interface.CurrentOptions, FileSystem);
			Sounds = new Sounds(CurrentHost);
			CurrentRoute = new CurrentRoute(CurrentHost, Renderer);

#if !ANDROID
			if ((CurrentHost.Platform == HostPlatform.GNULinux || CurrentHost.Platform == HostPlatform.FreeBSD) && (getuid() == 0 || geteuid() == 0))
			{
				Program.ShowMessageBox(
					@"You are currently running as the root user, or via the sudo command." + Environment.NewLine +
					@"This is a bad idea, please dont!", Translations.GetInterfaceString(HostApplication.OpenBve, new[] {"program","title"}));
			}
#endif

			TrainManager = new TrainManager(CurrentHost, Renderer, Interface.CurrentOptions, FileSystem);

			string folder = Program.FileSystem.GetDataFolder("Languages");
			Translations.LoadLanguageFiles(folder);

			folder = Program.FileSystem.GetDataFolder("Cursors");
			LibRender2.AvailableCursors.LoadCursorImages(Program.Renderer, folder);

			Interface.LoadControls(null, out Interface.CurrentControls);
			folder = Program.FileSystem.GetDataFolder("Controls");
			string file = Path.CombineFile(folder, "Default keyboard assignment.controls");
			Interface.LoadControls(file, out Control[] controls);
			Interface.AddControls(ref Interface.CurrentControls, controls);
			InputDevicePlugin.LoadPlugins(Program.FileSystem);

			if (result.RouteFile != null && !System.IO.File.Exists(result.RouteFile))
			{
				result.RouteFile = null;
			}
			if (result.TrainFolder != null && !System.IO.Directory.Exists(result.TrainFolder))
			{
				result.TrainFolder = null;
			}

			if (result.RouteFile != null && result.TrainFolder == null)
			{
				if (!CurrentHost.LoadPlugins(FileSystem, Interface.CurrentOptions, out string error, TrainManager, Renderer))
				{
					Program.ShowMessageBox(error, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "program", "title" }));
					throw new Exception("Unable to load the required plugins- Please reinstall OpenBVE");
				}
				Game.Reset(false);
				bool loaded = false;
				for (int i = 0; i < Program.CurrentHost.Plugins.Length; i++)
				{
					if (Program.CurrentHost.Plugins[i].Route != null && Program.CurrentHost.Plugins[i].Route.CanLoadRoute(result.RouteFile))
					{
						object Route = Program.CurrentRoute;
						Program.CurrentHost.Plugins[i].Route.LoadRoute(result.RouteFile, result.RouteEncoding, null, null, null, true, ref Route);
						Program.CurrentRoute = (CurrentRoute) Route;
						Program.Renderer.Lighting.OptionAmbientColor = CurrentRoute.Atmosphere.AmbientLightColor;
						Program.Renderer.Lighting.OptionDiffuseColor = CurrentRoute.Atmosphere.DiffuseLightColor;
						Program.Renderer.Lighting.OptionLightPosition = CurrentRoute.Atmosphere.LightPosition;
						loaded = true;
						break;
					}
				}

				if (!CurrentHost.UnloadPlugins(out error))
				{
					Program.ShowMessageBox(error, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "program", "title" }));
				}
				if (!loaded)
				{
					throw new Exception("No plugins capable of loading routefile " + result.RouteFile + " were found.");
				}
				if (!string.IsNullOrEmpty(Interface.CurrentOptions.TrainName)) {
					folder = Path.GetDirectoryName(result.RouteFile);
					while (true) {
						string trainFolder = Path.CombineDirectory(folder, "Train");
						if (System.IO.Directory.Exists(trainFolder)) {
							try
							{
								folder = Path.CombineDirectory(trainFolder, Interface.CurrentOptions.TrainName);
							}
							catch (Exception ex)
							{
								if (ex is ArgumentException) break;
							}
							if (System.IO.Directory.Exists(folder)) {
								file = Path.CombineFile(folder, "train.dat");
								if (!System.IO.File.Exists(file))
								{
									file = Path.CombineFile(folder, "train.xml");
								}
								if (System.IO.File.Exists(file)) {
									result.TrainFolder = folder;
									result.TrainEncoding = System.Text.Encoding.UTF8;
									for (int j = 0; j < Interface.CurrentOptions.TrainEncodings.Length; j++) {
										if (string.Compare(Interface.CurrentOptions.TrainEncodings[j].Value, result.TrainFolder, StringComparison.InvariantCultureIgnoreCase) == 0) {
											result.TrainEncoding = System.Text.Encoding.GetEncoding((int)Interface.CurrentOptions.TrainEncodings[j].Codepage);
											break;
										}
									}
								}
							} break;
						}
						if (folder == null) continue;
						System.IO.DirectoryInfo info = System.IO.Directory.GetParent(folder);
						if (info != null) folder = info.FullName;
						else break;
					}
				}
				Game.Reset(false);
			}

			if (result.RouteFile == null | result.TrainFolder == null) {
				Joysticks.RefreshJoysticks();
#if !ANDROID
				if (CurrentHost.Platform == HostPlatform.AppleOSX && IntPtr.Size != 4)
				{
					result.ExperimentalGLMenu = true;
				}
				else if (!result.ExperimentalGLMenu)
				{
					result = formMain.ShowMainDialog(result);
				}
#else
				result.ExperimentalGLMenu = true;
#endif
			} else {
				result.Start = true;
				Translations.SetInGameLanguage(Translations.CurrentLanguageCode);
			}

#if !ANDROID
			if (CurrentHost.Platform == HostPlatform.MicrosoftWindows)
			{
				SetProcessDPIAware();
			}
#endif

			if (result.ExperimentalGLMenu)
			{
				result.Start = true;
				result.RouteFile = null;
				result.TrainFolder = null;
				Translations.SetInGameLanguage(Translations.CurrentLanguageCode);
			}

			if (result.Start) {
				if (Initialize()) {
					try {
						MainLoop.StartLoopEx(result);
					} catch (Exception ex) {
						bool found = false;
						for (int i = 0; i < TrainManager.Trains.Count; i++) {
							if (TrainManager.Trains[i] != null && TrainManager.Trains[i].Plugin != null && TrainManager.Trains[i].Plugin.LastException != null)
							{
								CrashHandler.LoadingCrash(ex.Message, true);
								Program.ShowMessageBox(@"The train plugin " + TrainManager.Trains[i].Plugin.PluginTitle + @" caused a runtime exception: " + TrainManager.Trains[i].Plugin.LastException.Message, "OpenBVE");
								found = true;
								RestartArguments = "";
								break;
							}
						}
						if (!found)
						{
							if (ex is DllNotFoundException)
							{
								Interface.AddMessage(MessageType.Critical, false, "The required system library " + ex.Message + " was not found on the system.");
								Program.ShowMessageBox(@"The required system library " + ex.Message + @" was not found on this system.", Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "program", "title" }));
							}
							else
							{
Interface.AddMessage(MessageType.Critical, false, "The route and train loader encountered the following critical error: " + ex.Message);
CrashHandler.LoadingCrash(ex + Environment.StackTrace, false);
}
RestartArguments = "";
}
}
}
Deinitialize();
}
#if !ANDROID
if (RestartArguments != null) {
string arguments = (FileSystem.RestartArguments.Length != 0 & RestartArguments.Length != 0) ? FileSystem.RestartArguments + " " + RestartArguments : FileSystem.RestartArguments + RestartArguments;
try {
Process.Start(System.IO.File.Exists(FileSystem.RestartProcess) ? FileSystem.RestartProcess : Application.ExecutablePath, arguments);
if (CurrentHost.MonoRuntime) Environment.Exit(0);
} catch (Exception ex) {
ShowMessageBox(ex.Message + @"\n\nProcess = " + FileSystem.RestartProcess + @"\nArguments = " + arguments, Application.ProductName);
}
}
else
{
Deinitialize();
}
#endif
}
private static bool Initialize()
{
if (!CurrentHost.LoadPlugins(FileSystem, Interface.CurrentOptions, out string error, TrainManager, Renderer)) {
Program.ShowMessageBox(error, @"OpenBVE");
return false;
}
Joysticks.RefreshJoysticks();
Renderer.Camera.VerticalViewingAngle = 45.0.ToRadians();
Renderer.Camera.HorizontalViewingAngle = 2.0 * Math.Atan(Math.Tan(0.5 * Renderer.Camera.VerticalViewingAngle) * Renderer.Screen.AspectRatio);
Renderer.Camera.OriginalVerticalViewingAngle = Renderer.Camera.VerticalViewingAngle;
Renderer.Camera.ExtraViewingDistance = 50.0;
Renderer.Camera.ForwardViewingDistance = Interface.CurrentOptions.ViewingDistance;
Renderer.Camera.BackwardViewingDistance = 0.0;
Program.CurrentRoute.CurrentBackground.BackgroundImageDistance = Interface.CurrentOptions.ViewingDistance;
string programVersion = @"v" + Assembly.GetExecutingAssembly().GetName().Version + OpenBve.Program.VersionSuffix;
FileSystem.ClearLogFile(programVersion);
return true;
}
private static void Deinitialize()
{
Program.CurrentHost.UnloadPlugins(out _);
Sounds.DeInitialize();
Renderer.DeInitialize();
}
internal static void ShowMessageBox(string messageText, string captionText)
{
#if ANDROID
Program.FileSystem?.AppendToLogFile($"[{captionText}] {messageText}");
Console.WriteLine($"[{captionText}] {messageText}");
#else
if (CurrentHost.Platform == HostPlatform.AppleOSX && IntPtr.Size != 4)
{
var proc = new Process
{
StartInfo = new ProcessStartInfo
{
FileName = "/usr/bin/osascript",
Arguments = $"-e 'tell app "System Events" to display dialog "{messageText}"'",
UseShellExecute = false,
RedirectStandardOutput = true,
CreateNoWindow = true
}
};
proc.Start();
proc.WaitForExit();
}
else
{
MessageBox.Show(messageText, captionText, MessageBoxButtons.OK, MessageBoxIcon.Hand);
}
#endif
}
}
}