using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
#if !ANDROID
using System.Windows.Forms;
#endif
using LibRender2;
using LibRender2.Cameras;
using LibRender2.Menu;
using LibRender2.Overlays;
using LibRender2.Screens;
using LibRender2.Trains;
using LibRender2.Viewports;
using OpenBve.Graphics;
using OpenBve.Input;
using OpenBveApi.Colors;
using OpenBveApi.Runtime;
using OpenBveApi.Interface;
using OpenBveApi.Trains;
using OpenTK;
using OpenTK.Graphics;
using OpenTK.Input;
using OpenBveApi;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Math;
using OpenBveApi.Routes;
using OpenTK.Graphics.OpenGL;
using RouteManager2.MessageManager;
using SoundManager;
using TrainManager.Car;
using TrainManager.Trains;
using Path = System.IO.Path;
using Vector2 = OpenTK.Vector2;
using Control = OpenBveApi.Interface.Control;
using MouseCursor = LibRender2.MouseCursor;

namespace OpenBve
{
	internal class OpenBVEGame : GameWindow
	{
		private int TimeFactor = 1;
		private double TotalTimeElapsedForInfo;
		private double TotalTimeElapsedForSectionUpdate;
		private bool loadComplete;
		private bool firstFrame;
		private double RenderTimeElapsed;
		private double RenderRealTimeElapsed;
		private int lastTouchX = -1;
		private int lastTouchY = -1;

		public OpenBVEGame(int width, int height, GraphicsMode currentGraphicsMode, GameWindowFlags @default) : base(width, height, currentGraphicsMode, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "program", "title" }), @default)
		{
			Program.FileSystem.AppendToLogFile("Creating game window with standard context.");
#if !ANDROID
			if (Program.CurrentHost.Platform == HostPlatform.AppleOSX && IntPtr.Size != 4) return;
			try
			{
				string assemblyFolder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
				Icon ico = new Icon(OpenBveApi.Path.CombineFile(OpenBveApi.Path.CombineDirectory(assemblyFolder, "Data"), "icon.ico"));
				Icon = ico;
			}
			catch { }
#endif
		}

		public OpenBVEGame(int width, int height, GraphicsMode currentGraphicsMode, GameWindowFlags @default, GraphicsContextFlags flags) : base(width, height, currentGraphicsMode, Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "program", "title" }), @default, DisplayDevice.Default, 3, 0, flags)
		{
			Program.FileSystem.AppendToLogFile("Creating game window with forwards-compatible context.");
#if !ANDROID
			if (Program.CurrentHost.Platform == HostPlatform.AppleOSX && IntPtr.Size != 4)
			{
				Interface.CurrentOptions.ForceForwardsCompatibleContext = true;
				return;
			}
			try
			{
				var assemblyFolder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
				Icon ico = new Icon(OpenBveApi.Path.CombineFile(OpenBveApi.Path.CombineDirectory(assemblyFolder, "Data"), "icon.ico"));
				Icon = ico;
			}
			catch { }
#endif
		}

		protected override void OnRenderFrame(FrameEventArgs e)
		{
			if (!firstFrame) return;

			if (Program.Renderer.RenderThreadJobWaiting)
			{
				while (!Program.Renderer.RenderThreadJobs.IsEmpty)
				{
					Program.Renderer.RenderThreadJobs.TryDequeue(out ThreadStart currentJob);
					currentJob();
					lock (currentJob) { Monitor.Pulse(currentJob); }
				}
			}

			Program.Renderer.RenderThreadJobWaiting = false;
			double TimeElapsed = RenderTimeElapsed;
			double RealTimeElapsed = RenderRealTimeElapsed;

			if (Program.Renderer.CurrentInterface != InterfaceType.Normal)
			{
				MainLoop.UpdateControlRepeats(0.0);
				MainLoop.ProcessKeyboard();
				MainLoop.ProcessControls(0.0);
				if (Program.Renderer.CurrentInterface == InterfaceType.Pause) Thread.Sleep(10);
				Program.Renderer.RenderScene(TimeElapsed, RealTimeElapsed);
				SwapBuffers();
				if (MainLoop.Quit != QuitMode.ContinueGame)
				{
					Close();
					if (Program.CurrentHost.MonoRuntime && MainLoop.Quit == QuitMode.QuitProgram) Environment.Exit(0);
				}
				return;
			}

			if (TotalTimeElapsedForInfo >= 0.2)
			{
				Program.Renderer.FrameRate = RenderFrequency;
				TotalTimeElapsedForInfo = 0.0;
			}

			if (Program.Renderer.PreviousInterface != InterfaceType.Normal)
			{
				ObjectManager.UpdateAnimatedWorldObjects(0.0, false);
				Program.Renderer.CurrentInterface = InterfaceType.Normal;
			}
			else
			{
				ObjectManager.UpdateAnimatedWorldObjects(TimeElapsed, false);
			}

			CameraViewMode cameraMode = Program.Renderer.Camera.CurrentMode;
			if (cameraMode == CameraViewMode.Interior || cameraMode == CameraViewMode.InteriorLookAhead || cameraMode == CameraViewMode.Exterior)
			{
				CameraProperties cameraProperties = Program.Renderer.Camera;
				TrackFollower trackFollower = Program.Renderer.CameraTrackFollower;

				if (cameraProperties.IsTransitioning) cameraProperties.CameraCarTransitionTimer += RealTimeElapsed;
				if (cameraProperties.ModeTransitionTimer < 1.0) cameraProperties.ModeTransitionTimer += RealTimeElapsed / Interface.CurrentOptions.CameraTransitionSpeed;
				double carTransitionProgress = Math.Min(1.0, cameraProperties.CameraCarTransitionTimer / Interface.CurrentOptions.CameraTransitionSpeed);
				if ((cameraMode == CameraViewMode.Exterior && Interface.CurrentOptions.CameraExteriorTransition == false) || (cameraMode != CameraViewMode.Exterior && Interface.CurrentOptions.CameraInteriorTransition == false) || cameraMode == CameraViewMode.Interior)
				{
					carTransitionProgress = 1.0;
					cameraProperties.ModeTransitionTimer = 1.0;
				}
				if (carTransitionProgress >= 1.0)
				{
					cameraProperties.IsTransitioning = false;
					if (cameraProperties.TargetCameraCar != -1)
					{
						cameraProperties.PreviousCameraCar = TrainManager.PlayerTrain.CameraCar;
						TrainManager.PlayerTrain.CameraCar = cameraProperties.TargetCameraCar;
						cameraProperties.TargetCameraCar = -1;
						cameraProperties.IsTransitioning = true;
						cameraProperties.CameraCarTransitionTimer = 0.0;
						carTransitionProgress = 0.0;
					}
				}

				CarBase previousCar = (cameraProperties.IsTransitioning && cameraProperties.PreviousCameraCar != -1) ? TrainManager.PlayerTrain.Cars[cameraProperties.PreviousCameraCar] : null;
				TrainManager.PlayerTrain.Cars[TrainManager.PlayerTrain.CameraCar].UpdateCamera(previousCar, carTransitionProgress);

				if (cameraProperties.ModeTransitionTimer < 1.0)
				{
					double modeTransitionLinear = Math.Min(1.0, cameraProperties.ModeTransitionTimer);
					double modeTransitionCosine = (1.0 - Math.Cos(modeTransitionLinear * Math.PI)) / 2.0;
					var startAnchor = cameraProperties.ModeTransitionStart;

					trackFollower.WorldPosition = OpenBveApi.Math.Vector3.CosineInterpolate(startAnchor.Position, trackFollower.WorldPosition, modeTransitionLinear);
					trackFollower.WorldDirection = OpenBveApi.Math.Vector3.CosineInterpolate(startAnchor.Direction, trackFollower.WorldDirection, modeTransitionLinear);
					trackFollower.WorldDirection.Normalize();
					trackFollower.WorldUp = OpenBveApi.Math.Vector3.CosineInterpolate(startAnchor.Up, trackFollower.WorldUp, modeTransitionLinear);
					trackFollower.WorldUp.Normalize();
					trackFollower.WorldSide = OpenBveApi.Math.Vector3.CosineInterpolate(startAnchor.Side, trackFollower.WorldSide, modeTransitionLinear);
					trackFollower.WorldSide.Normalize();
					trackFollower.UpdateAbsolute(startAnchor.TrackPosition + (trackFollower.TrackPosition - startAnchor.TrackPosition) * modeTransitionCosine, false, false);

					cameraProperties.AlignmentDirection.Yaw = startAnchor.Alignment.Yaw * (1.0 - modeTransitionCosine);
					cameraProperties.AlignmentDirection.Pitch = startAnchor.Alignment.Pitch * (1.0 - modeTransitionCosine);
					cameraProperties.AlignmentDirection.Roll = startAnchor.Alignment.Roll * (1.0 - modeTransitionCosine);
					cameraProperties.AlignmentDirection.Position = startAnchor.Alignment.Position * (1.0 - modeTransitionCosine);
					cameraProperties.AlignmentDirection.Zoom = startAnchor.Alignment.Zoom + (0.0 - startAnchor.Alignment.Zoom) * modeTransitionCosine;
				}
			}

			if (Program.Renderer.Camera.CurrentRestriction == CameraRestrictionMode.NotAvailable || Program.Renderer.Camera.CurrentRestriction == CameraRestrictionMode.Restricted3D)
			{
				TrainManager.PlayerTrain.DriverBody.Update(TimeElapsed);
			}

			double camDelta = TimeFactor != 1 ? TimeElapsed / TimeFactor : TimeElapsed;
			World.UpdateAbsoluteCamera(camDelta);
			// Aktifkan guncangan kabin & FOV realistis berdasarkan kecepatan kereta
			MainLoop.UpdateRealisticCameraEffects(camDelta);

			Program.TrainManager.UpdateTrainObjects(TimeElapsed, false);
			if (Program.Renderer.Camera.CurrentMode == CameraViewMode.Interior | Program.Renderer.Camera.CurrentMode == CameraViewMode.InteriorLookAhead | Program.Renderer.Camera.CurrentMode == CameraViewMode.Exterior)
			{
				int d = TrainManager.PlayerTrain.DriverCar;
				Program.Renderer.Camera.CurrentSpeed = TrainManager.PlayerTrain.Cars[d].CurrentSpeed;
			}
			else
			{
				Program.Renderer.Camera.CurrentSpeed = 0.0;
			}

			Program.Renderer.Camera.AlignmentDirection = new CameraAlignment();
			if (MainLoop.Quit != QuitMode.ContinueGame)
			{
				Exit();
				if (Program.CurrentHost.MonoRuntime && MainLoop.Quit == QuitMode.QuitProgram) Environment.Exit(0);
			}

			if (Program.CurrentRoute.DynamicLighting)
			{
				Program.Renderer.Lighting.UpdateLighting(Program.CurrentRoute.SecondsSinceMidnight, Program.CurrentRoute.LightDefinitions);
			}
			Program.Renderer.RenderScene(TimeElapsed, RealTimeElapsed);
			Program.Sounds.Update(TimeElapsed);
			Program.Renderer.GameWindow.SwapBuffers();
			Game.UpdateBlackBox();

			MainLoop.UpdateControlRepeats(RealTimeElapsed);
			MainLoop.ProcessKeyboard();
			MainLoop.UpdateMouse(RealTimeElapsed);
			MainLoop.ProcessControls(TimeElapsed);
CPreciseTimer.GetElapsedTime();
ProcessEvents();
if (IsExiting) Loading.Cancel = true;
double routeProgress = 1.0, trainProgress = 0.0;
for (int i = 0; i < Program.CurrentHost.Plugins.Length; i++)
{
if (Program.CurrentHost.Plugins[i].Route != null && Program.CurrentHost.Plugins[i].Route.IsLoading)
{
routeProgress = Program.CurrentHost.Plugins[i].Route.CurrentProgress;
trainProgress = 0.0;
break;
}
if (Program.CurrentHost.Plugins[i].Train != null && Program.CurrentHost.Plugins[i].Train.IsLoading)
{
trainProgress = Program.CurrentHost.Plugins[i].Train.CurrentProgress;
}
}
double trainProgressWeight = 1.0 / Program.TrainManager.Trains.Count;
double finalTrainProgress = Program.TrainManager.Trains.Count != 0 ? (Loading.LoadedTrain * trainProgressWeight) + trainProgressWeight * trainProgress : 0.0;
Program.Renderer.Loading.SetLoadingBkg(Program.CurrentRoute.Information.LoadingScreenBackground);
Program.Renderer.Loading.DrawLoadingScreen(Program.Renderer.Fonts.SmallFont, routeProgress, finalTrainProgress);
SwapBuffers();
if (Program.Renderer.RenderThreadJobWaiting)
{
while (!Program.Renderer.RenderThreadJobs.IsEmpty)
{
Program.Renderer.RenderThreadJobs.TryDequeue(out ThreadStart currentJob);
currentJob();
lock (currentJob) { Monitor.Pulse(currentJob); }
}
Program.Renderer.RenderThreadJobWaiting = false;
}
double time = CPreciseTimer.GetElapsedTime();
double wait = 1000.0 / 60.0 - time * 1000 - 50;
if (wait > 0) Thread.Sleep((int)(wait));
}
if (Loading.Cancel) { Exit(); return; }
Program.Renderer.PopMatrix(MatrixMode.Modelview);
Program.Renderer.PopMatrix(MatrixMode.Projection);
SetupSimulation();
}
}
}