#if !ANDROID
using Microsoft.Win32;
using System.Windows.Forms;
#endif
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace OpenBveApi.FileSystem {
	/// <summary>Represents the program's organization of files and folders.</summary>
	public class FileSystem {
		public string DataFolder;
		public string PackageDatabaseFolder => Path.CombineDirectory(SettingsFolder, "PackageDatabase");
		public string SettingsFolder;
		public string InitialRouteFolder;
		public string InitialTrainFolder;
		public string RestartProcess;
		public string RestartArguments;
		public string RouteInstallationDirectory;
		public string TrainInstallationDirectory;
		public string OtherInstallationDirectory;
		public string LoksimPackageInstallationDirectory;
		public string LoksimDataDirectory;
		public string MSTSDirectory;
		internal string[] NotUnderstoodLines;
		internal int Version;
		private readonly HostInterface currentHost;

		private static string GetSafeAssemblyLocation()
		{
			string loc = Assembly.GetEntryAssembly()?.Location;
			if (string.IsNullOrEmpty(loc))
			{
				loc = System.IO.Path.Combine(AppContext.BaseDirectory, "OpenBve.dll");
			}
			return loc;
		}

		private static string GetSafeAssemblyFolder()
		{
			string folder = System.IO.Path.GetDirectoryName(GetSafeAssemblyLocation());
			return string.IsNullOrEmpty(folder) ? AppContext.BaseDirectory : folder;
		}

		/// <summary>Creates a new instance of this class with default locations.</summary>
		internal FileSystem(HostInterface Host)
		{
			currentHost = Host;
			string assemblyFile = GetSafeAssemblyLocation();
			string assemblyFolder = GetSafeAssemblyFolder();

#if ANDROID
			string externalRoot = "/storage/emulated/0/OpenBVE";
			string userDataFolder = Directory.Exists("/storage/emulated/0") ? externalRoot : Path.CombineDirectory(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "OpenBVE");
			DataFolder = Path.CombineDirectory(userDataFolder, "Data");
			if (!Directory.Exists(DataFolder))
			{
				DataFolder = Path.CombineDirectory(assemblyFolder, "Data");
			}
			SettingsFolder = Path.CombineDirectory(userDataFolder, "Settings");
			InitialRouteFolder = Path.CombineDirectory(Path.CombineDirectory(userDataFolder, "Railway"), "Route");
			RouteInstallationDirectory = Path.CombineDirectory(userDataFolder, "Railway");
			InitialTrainFolder = Path.CombineDirectory(userDataFolder, "Train");
			TrainInstallationDirectory = Path.CombineDirectory(userDataFolder, "Train");
			OtherInstallationDirectory = Path.CombineDirectory(userDataFolder, "Other");
			LoksimPackageInstallationDirectory = Path.CombineDirectory(userDataFolder, "Loksim3D");
			LoksimDataDirectory = LoksimPackageInstallationDirectory;
#else
			string userDataFolder = Path.CombineDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenBve");
			if (currentHost != null && currentHost.Platform != HostPlatform.MicrosoftWindows)
			{
				if (File.Exists(userDataFolder))
				{
					int i = 0;
					while (File.Exists(userDataFolder))
					{
						userDataFolder = Path.CombineDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenBve-" + i);
						i++;
						if (i == 10)
						{
							throw new Exception("Failed to find a valid path for UserData folder.");
						}
					}
				}
			}
			DataFolder = Path.CombineDirectory(assemblyFolder, "Data");
			SettingsFolder = Path.CombineDirectory(userDataFolder, "Settings");
			InitialRouteFolder = Path.CombineDirectory(Path.CombineDirectory(Path.CombineDirectory(userDataFolder, "LegacyContent"), "Railway"), "Route");
			RouteInstallationDirectory = Path.CombineDirectory(Path.CombineDirectory(userDataFolder, "LegacyContent"), "Railway");
			InitialTrainFolder = Path.CombineDirectory(Path.CombineDirectory(userDataFolder, "LegacyContent"), "Train");
			TrainInstallationDirectory = Path.CombineDirectory(Path.CombineDirectory(userDataFolder, "LegacyContent"), "Train");
			OtherInstallationDirectory = Path.CombineDirectory(Path.CombineDirectory(userDataFolder, "LegacyContent"), "Other");
			LoksimPackageInstallationDirectory = Path.CombineDirectory(Path.CombineDirectory(userDataFolder, "ManagedContent"), "Loksim3D");
			if (currentHost.Platform == HostPlatform.MicrosoftWindows)
			{
				try
				{
					RegistryKey key = Registry.CurrentUser.OpenSubKey("SOFTWARE\\Loksim-Group\\Install");
					LoksimDataDirectory = key != null ? key.GetValue("InstallDataDirPath").ToString() : LoksimPackageInstallationDirectory;
				}
				catch
				{
					LoksimDataDirectory = LoksimPackageInstallationDirectory;
				}
			}
			else
			{
				LoksimDataDirectory = LoksimPackageInstallationDirectory;
			}
#endif
			RestartProcess = assemblyFile;
			RestartArguments = string.Empty;
		}

		public static FileSystem FromCommandLineArgs(string[] args, HostInterface Host) {
			foreach (string arg in args) {
				if (arg.StartsWith("/filesystem=", StringComparison.OrdinalIgnoreCase)) {
					return FromConfigurationFile(arg.Substring(12), Host);
				}
			}
			string assemblyFolder = GetSafeAssemblyFolder();
			string configFile = Path.CombineFile(Path.CombineDirectory(Path.CombineDirectory(assemblyFolder, "UserData"), "Settings"), "filesystem.cfg");
			if (File.Exists(configFile)) {
				return FromConfigurationFile(configFile, Host);
			}
			configFile = Path.CombineFile(Path.CombineDirectory(Path.CombineDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenBve"), "Settings"), "filesystem.cfg");
			if (File.Exists(configFile))
			{
				return FromConfigurationFile(configFile, Host);
			}	
			return new FileSystem(Host);
		}

		public void SaveCurrentFileSystemConfiguration()
		{
			string file = Path.CombineFile(SettingsFolder, "FileSystem.cfg");
			StringBuilder newLines = new StringBuilder();
			newLines.AppendLine("Version=2");
			try
			{
				if (File.Exists(file))
				{
					string[] lines = File.ReadAllLines(file, Encoding.UTF8);
					for (int i = 0; i < lines.Length; i++)
					{
						string line = ReplacePath(lines[i]);
						int equals = line.IndexOf('=');
						if (equals >= 0)
						{
							string key = line.Substring(0, equals).Trim(new char[] { }).ToLowerInvariant();
							switch (key)
							{
								case "data":
								case "settings":
								case "initialroute":
								case "initialtrain":
								case "restartprocess":
								case "restartarguments":
									newLines.AppendLine(line);
									break;
							}
						}
					}
				}
				else
				{
					newLines.AppendLine("Data=" + DataFolder);
					newLines.AppendLine("Settings=" + SettingsFolder);
					newLines.AppendLine("InitialRoute=" + InitialRouteFolder);
					newLines.AppendLine("InitialTrain=" + InitialTrainFolder);
					newLines.AppendLine("RestartProcess=" + RestartProcess);
					newLines.AppendLine("RestartArguments=" + RestartArguments);
				}
				if (RouteInstallationDirectory != null && Directory.Exists(RouteInstallationDirectory))
				{
					newLines.AppendLine("RoutePackageInstall=" + ReplacePath(RouteInstallationDirectory));
				}
				if (TrainInstallationDirectory != null && Directory.Exists(TrainInstallationDirectory))
				{
					newLines.AppendLine("TrainPackageInstall=" + ReplacePath(TrainInstallationDirectory));
				}
				if (OtherInstallationDirectory != null && Directory.Exists(OtherInstallationDirectory))
				{
					newLines.AppendLine("OtherPackageInstall=" + ReplacePath(OtherInstallationDirectory));
				}
				if (LoksimPackageInstallationDirectory != null && Directory.Exists(LoksimPackageInstallationDirectory))
				{
					newLines.AppendLine("LoksimPackageInstall=" + ReplacePath(LoksimPackageInstallationDirectory));
				}
				if (MSTSDirectory != null && Directory.Exists(OtherInstallationDirectory))
				{
					newLines.AppendLine("MSTSTrainset=" + ReplacePath(MSTSDirectory));
				}
				if (NotUnderstoodLines != null && NotUnderstoodLines.Length != 0)
				{
					for (int i = 0; i < NotUnderstoodLines.Length; i++)
					{
						newLines.Append(NotUnderstoodLines[i]);
					}
				}
				File.WriteAllText(file, newLines.ToString(), new UTF8Encoding(true));
			}
			catch { }
		}

		internal static string ReplacePath(string line)
		{
			try
			{
				line = line.Replace(GetSafeAssemblyLocation(), "$[AssemblyFile]");
				line = line.Replace(GetSafeAssemblyFolder(), "$[AssemblyFolder]");
				line = line.Replace(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "$[ApplicationData]");
				line = line.Replace(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "$[CommonApplicationData]");
				line = line.Replace(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "$[Personal]");
			}
			catch { }
			return line;
		}

		public void CreateFileSystem() {
			try
			{
				if (!string.IsNullOrEmpty(SettingsFolder) && !Directory.Exists(SettingsFolder))
				{
					Directory.CreateDirectory(SettingsFolder);
				}
			}
			catch(Exception ex)
			{
				AppendToLogFile("Failed to create the Settings Folder with exception " + ex);
			}

			try
			{
				if (!string.IsNullOrEmpty(InitialRouteFolder) && !Directory.Exists(InitialRouteFolder))
				{
					Directory.CreateDirectory(InitialRouteFolder);
				}
			}
			catch(Exception ex)
			{
				AppendToLogFile("Failed to create the Initial Route Folder with exception " + ex);
			}

			try
			{
				if (!string.IsNullOrEmpty(InitialTrainFolder) && !Directory.Exists(InitialTrainFolder))
				{
					Directory.CreateDirectory(InitialTrainFolder);
				}
			}
			catch(Exception ex)
			{
				AppendToLogFile("Failed to create the Initial Train Folder with exception " + ex);
			}
		}

		public string GetDataFolder(params string[] subfolders) {
			string folder = DataFolder;
			foreach (string subfolder in subfolders) {
				folder = Path.CombineDirectory(folder, subfolder);
			}
			return folder;
		}

string objectFolder = Path.CombineDirectory(currentFolder, "Object");
string soundFolder = Path.CombineDirectory(currentFolder, "Sound");
if (Directory.Exists(routeFolder) && Directory.Exists(objectFolder) && Directory.Exists(soundFolder))
{
AppendToLogFile(currentFolder + " : Railway folder found.");
return currentFolder;
}
if (Directory.Exists(routeFolder) && Directory.Exists(objectFolder))
{
candidate = currentFolder;
}
DirectoryInfo directoryInfo = Directory.GetParent(currentFolder);
if (directoryInfo == null)
{
if (candidate != null)
{
AppendToLogFile(currentFolder + " : The best candidate for the Railway folder has been selected- Sound folder not detected.");
return candidate;
}
break;
}
currentFolder = directoryInfo.FullName;
}
}
catch { }
AppendToLogFile("No Railway folder found- Returning the " + Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "program", "title" }) + " startup path.");
return startupPath;
}
}
}