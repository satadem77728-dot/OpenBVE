using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
#if !ANDROID
using DavyKager;
#endif
using LibRender2.Cameras;
using LibRender2.Screens;
using OpenBve.Input;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Runtime;
using OpenTK;
using OpenTK.Input;
using OpenTK.Graphics.OpenGL;
using TrainManager;
using ButtonState = OpenTK.Input.ButtonState;

namespace OpenBve
{
	internal static partial class MainLoop
	{
		internal static QuitMode Quit = QuitMode.ContinueGame;
		internal static bool BlockKeyRepeat;
		internal static int TimeFactor = 1;
		internal static double timeSinceLastMouseEvent;
		internal static LaunchParameters currentResult;
		private static double kioskModeTimer;

		internal static void StartLoopEx(LaunchParameters result)
		{
			Program.Sounds.Initialize(Interface.CurrentOptions.SoundRange);

			Program.FileSystem.AppendToLogFile(@"Attached Joysticks:", false);
			Program.FileSystem.AppendToLogFile(@"--------------------", false);
			for (int i = 0; i < Program.Joysticks.AttachedJoysticks.Count; i++)
			{
				Guid key = Program.Joysticks.AttachedJoysticks.ElementAt(i).Key;
				Program.FileSystem.AppendToLogFile(Program.Joysticks.AttachedJoysticks[key].ToString(), false);
			}
			Program.FileSystem.AppendToLogFile(@"--------------------", false);

			Program.FileSystem.AppendToLogFile("Detected Platform: " + Program.CurrentHost.Platform);
			Program.FileSystem.AppendToLogFile("Backend: " + (Interface.CurrentOptions.PreferNativeBackend ? "Native" : "SDL2"));
			Program.FileSystem.AppendToLogFile("User Interface Size: " + Interface.CurrentOptions.UserInterfaceFolder);
			Program.FileSystem.AppendToLogFile("User Interface Scale Factor: " + Interface.CurrentOptions.UserInterfaceScaleFactor);
#if !ANDROID
			if (Program.CurrentHost.Platform == HostPlatform.MicrosoftWindows)
			{
				try
				{
					Tolk.Load();
					string name = Tolk.DetectScreenReader();
					if (!string.IsNullOrEmpty(name))
					{
						Interface.CurrentOptions.ScreenReaderAvailable = true;
						Program.FileSystem.AppendToLogFile("Supported screen reader driver " + name + " initialised.");
					}
					else
					{
						Program.FileSystem.AppendToLogFile("No supported screen reader found.");
					}
				}
				catch
				{
					Program.FileSystem.AppendToLogFile("Loading the screen reader driver failed.");
				}
			}
#endif
			if (result.InitialStation != null)
			{
				Program.CurrentRoute.InitialStationName = result.InitialStation;
			}
			if (result.StartTime != 0)
			{
				Program.CurrentRoute.InitialStationTime = result.StartTime;
			}

			Game.InitialAIDriver = result.AIDriver;
			Game.InitialReversedConsist = result.ReverseConsist;
			if (result.FullScreen)
			{
				Interface.CurrentOptions.FullscreenMode = true;
			}
			if (result.Width != 0 && result.Height != 0)
			{
				if (Interface.CurrentOptions.FullscreenMode)
				{
					Interface.CurrentOptions.FullscreenWidth = result.Width;
					Interface.CurrentOptions.FullscreenHeight = result.Height;
				}
				else
				{
					Interface.CurrentOptions.WindowWidth = result.Width;
					Interface.CurrentOptions.WindowHeight = result.Height;
				}
			}

			Program.FileSystem.AppendToLogFile("Using OpenGL ES 3.0 / OpenGL 4 renderer");
			if (Interface.CurrentOptions.FullscreenMode)
			{
				Program.FileSystem.AppendToLogFile("Initialising full-screen game window of size " + Interface.CurrentOptions.FullscreenWidth + " x " + Interface.CurrentOptions.FullscreenHeight);
			}
			else
			{
				Program.FileSystem.AppendToLogFile("Initialising game window of size " + Interface.CurrentOptions.WindowWidth + " x " + Interface.CurrentOptions.WindowHeight);
			}
			Screen.Initialize();
			currentResult = result;
			Program.Renderer.GameWindow.Closing += OpenTKQuit;
			Program.Renderer.GameWindow.Run();
		}

		/// <summary>Memperbarui efek guncangan kabin & FOV realistis setiap frame berdasarkan kecepatan kereta</summary>
		internal static void UpdateRealisticCameraEffects(double TimeElapsed)
		{
			if (Program.Renderer?.Camera == null) return;
			double speedMps = TrainManagerBase.PlayerTrain != null ? TrainManagerBase.PlayerTrain.CurrentSpeed : 0.0;
			Program.Renderer.Camera.ApplyRealisticCabinShake(TimeElapsed, speedMps);
		}

		/// <summary>Kontrol sentuh layar Android untuk menoleh kamera kabin / eksterior</summary>
		internal static void ProcessTouchCameraDrag(double deltaX, double deltaY)
		{
			if (Program.Renderer?.Camera == null) return;
			double sensitivity = (Program.Renderer.Camera.CurrentMode == CameraViewMode.Interior || Program.Renderer.Camera.CurrentMode == CameraViewMode.InteriorLookAhead) ? 0.0045 : 0.0085;
			Program.Renderer.Camera.AlignmentDirection.Yaw += deltaX * sensitivity;
			Program.Renderer.Camera.AlignmentDirection.Pitch -= deltaY * sensitivity;
		}

		private static void OpenTKQuit(object sender, CancelEventArgs e)
		{
			Quit = QuitMode.QuitProgram;
		}

		internal static MouseState currentMouseState, previousMouseState;
		internal static bool MouseGrabEnabled = false;
		internal static bool MouseGrabIgnoreOnce = false;
		internal static OpenBveApi.Math.Vector2 MouseGrabTarget = new OpenBveApi.Math.Vector2(0.0, 0.0);

		internal static void mouseDownEvent(object sender, MouseButtonEventArgs e)
		{
			if (Program.Renderer.CurrentInterface == InterfaceType.LoadScreen)
			{
				return;
			}
			timeSinceLastMouseEvent = 0;
			if (e.Button == MouseButton.Right)
			{
				MouseGrabEnabled = !MouseGrabEnabled;
				MouseGrabIgnoreOnce = true;
			}
			if (e.Button == MouseButton.Left)
			{
				switch (Program.Renderer.CurrentInterface)
				{
					case InterfaceType.Normal:
						Program.Renderer.Touch.TouchCheck(new Vector2(e.X, e.Y));
						break;
					case InterfaceType.Menu:
					case InterfaceType.GLMainMenu:
						Game.Menu.ProcessMouseDown(e.X, e.Y);
						break;
					case InterfaceType.SwitchChangeMap:
						Game.SwitchChangeDialog.ProcessMouseDown(e.X, e.Y);
						break;
				}
			}
		}

		internal static void mouseUpEvent(object sender, MouseButtonEventArgs e)
		{
			if (Program.Renderer.CurrentInterface == InterfaceType.LoadScreen)
			{
				return;
			}
			timeSinceLastMouseEvent = 0;
			if (e.Button == MouseButton.Left)
			{
				if (Program.Renderer.CurrentInterface == InterfaceType.Normal)
				{
					Program.Renderer.Touch.LeaveCheck(new Vector2(e.X, e.Y));
				}
			}
		}

		internal static void mouseMoveEvent(object sender, MouseMoveEventArgs e)
		{
			timeSinceLastMouseEvent = 0;
			switch (Program.Renderer.CurrentInterface)
			{
				case InterfaceType.Menu:
				case InterfaceType.GLMainMenu:
					Game.Menu.ProcessMouseMove(e.X, e.Y);
					break;
				case InterfaceType.SwitchChangeMap:
					Game.SwitchChangeDialog.ProcessMouseMove(e.X, e.Y);
					break;
			}
		}

		internal static void mouseWheelEvent(object sender, MouseWheelEventArgs e)
		{
			timeSinceLastMouseEvent = 0;
			if (Program.Renderer.CurrentInterface >= InterfaceType.Menu)
			{
				Game.Menu.ProcessMouseScroll(e.Delta);
			}
		}

		internal static void UpdateMouse(double TimeElapsed)
		{
			if (Program.Renderer.CurrentInterface < InterfaceType.Menu)
			{
				timeSinceLastMouseEvent += TimeElapsed;
			}
			else
			{
				timeSinceLastMouseEvent = 0;
			}

			if (Interface.CurrentOptions.CursorHideDelay > 0 && timeSinceLastMouseEvent > Interface.CurrentOptions.CursorHideDelay)
			{
				Program.Renderer.GameWindow.CursorVisible = false;
			}
			else
			{
				Program.Renderer.GameWindow.CursorVisible = true;
			}

			if (MainLoop.MouseGrabEnabled)
			{
				double factor = (Program.Renderer.Camera.CurrentMode == CameraViewMode.Interior || Program.Renderer.Camera.CurrentMode == CameraViewMode.InteriorLookAhead) ? 1.0 : 3.0;
				Program.Renderer.Camera.AlignmentDirection.Yaw += factor * MouseGrabTarget.X;
				Program.Renderer.Camera.AlignmentDirection.Pitch -= factor * MouseGrabTarget.Y;
				MouseGrabTarget = OpenBveApi.Math.Vector2.Null;
			}
		}

		private static KeyboardModifier CurrentKeyboardModifier = KeyboardModifier.None;

		internal static void ProcessKeyboard()
		{
			if (Interface.CurrentOptions.UseJoysticks)
			{
				for (int k = 0; k < Program.Joysticks.AttachedJoysticks.Count; k++)
				{
					Guid guid = Program.Joysticks.AttachedJoysticks.ElementAt(k).Key;
					Program.Joysticks.AttachedJoysticks[guid].Poll();
				}
			}
			if (Program.Renderer.CurrentInterface >= InterfaceType.Menu && Game.Menu.IsCustomizingControl())
			{
				if (Interface.CurrentOptions.UseJoysticks)
				{
					for (int k = 0; k < Program.Joysticks.AttachedJoysticks.Count; k++)
					{
						Guid guid = Program.Joysticks.AttachedJoysticks.ElementAt(k).Key;
						int axes = Program.Joysticks.AttachedJoysticks[guid].AxisCount();
						for (int i = 0; i < axes; i++)
						{
							double aa = Program.Joysticks.AttachedJoysticks[guid].GetAxis(i);
							if (aa < -0.75) { Game.Menu.SetControlJoyCustomData(guid, JoystickComponent.Axis, i, -1); return; }
							if (aa > 0.75) { Game.Menu.SetControlJoyCustomData(guid, JoystickComponent.Axis, i, 1); return; }
						}
						int buttons = Program.Joysticks.AttachedJoysticks[guid].ButtonCount();
						for (int i = 0; i < buttons; i++)
						{
							if (Program.Joysticks.AttachedJoysticks[guid].GetButton(i) == ButtonState.Pressed) { Game.Menu.SetControlJoyCustomData(guid, JoystickComponent.Button, i, 1); return; }
						}
						int hats = Program.Joysticks.AttachedJoysticks[guid].HatCount();
						for (int i = 0; i < hats; i++)
						{
							JoystickHatState hat = Program.Joysticks.AttachedJoysticks[guid].GetHat(i);
							if (hat.Position != HatPosition.Centered) { Game.Menu.SetControlJoyCustomData(guid, JoystickComponent.Hat, i, (int)hat.Position); return; }
						}
					}
				}
				return;
			}
			if (MouseGrabEnabled)
			{
				previousMouseState = currentMouseState;
				currentMouseState = Mouse.GetState();
				if (previousMouseState != currentMouseState)
				{
Interface.CurrentControls[i].DigitalState == DigitalControlState.ReleasedAcknowledged)
{
if (axisState > 0.67) Interface.CurrentControls[i].DigitalState = DigitalControlState.Pressed;
}
else
{
if (axisState < 0.33) Interface.CurrentControls[i].DigitalState = DigitalControlState.Released;
}
}
break;
}
}
break;
case JoystickComponent.Button:
var buttonState = Program.Joysticks.GetButton(currentDevice, Interface.CurrentControls[i].Element);
if (buttonState.ToString() != Interface.CurrentControls[i].LastState)
{
if (TrainManager.PlayerTrain != null)
{
TrainManager.PlayerTrain.Handles.Power.ResetSpring();
TrainManager.PlayerTrain.Handles.Brake.ResetSpring();
}
if (buttonState == ButtonState.Pressed)
{
Interface.CurrentControls[i].AnalogState = 1.0;
Interface.CurrentControls[i].DigitalState = DigitalControlState.Pressed;
AddControlRepeat(i);
}
else
{
Interface.CurrentControls[i].AnalogState = 0.0;
Interface.CurrentControls[i].DigitalState = DigitalControlState.Released;
RemoveControlRepeat(i);
}
Interface.CurrentControls[i].LastState = buttonState.ToString();
}
break;
case JoystickComponent.Hat:
var hatState = Program.Joysticks.GetHat(currentDevice, Interface.CurrentControls[i].Element).Position;
if (hatState.ToString() != Interface.CurrentControls[i].LastState)
{
if (TrainManager.PlayerTrain != null)
{
TrainManager.PlayerTrain.Handles.Power.ResetSpring();
TrainManager.PlayerTrain.Handles.Brake.ResetSpring();
}
if ((int)hatState == Interface.CurrentControls[i].Direction)
{
Interface.CurrentControls[i].AnalogState = 1.0;
Interface.CurrentControls[i].DigitalState = DigitalControlState.Pressed;
AddControlRepeat(i);
}
else
{
Interface.CurrentControls[i].AnalogState = 0.0;
Interface.CurrentControls[i].DigitalState = DigitalControlState.Released;
RemoveControlRepeat(i);
}
Interface.CurrentControls[i].LastState = hatState.ToString();
}
break;
}
}
}
internal static void SaveCameraSettings()
{
switch (Program.Renderer.Camera.CurrentMode)
{
case CameraViewMode.Interior:
case CameraViewMode.InteriorLookAhead:
TrainManagerBase.PlayerTrain.Cars[TrainManagerBase.PlayerTrain.CameraCar].InteriorCamera = Program.Renderer.Camera.Alignment;
break;
case CameraViewMode.Exterior:
Program.Renderer.Camera.SavedExterior = Program.Renderer.Camera.Alignment;
Program.Renderer.Camera.SavedExterior.CameraCar = TrainManagerBase.PlayerTrain.CameraCar;
break;
case CameraViewMode.Track:
case CameraViewMode.FlyBy:
case CameraViewMode.FlyByZooming:
Program.Renderer.Camera.SavedTrack = Program.Renderer.Camera.Alignment;
break;
}
}
internal static void RestoreCameraSettings()
{
switch (Program.Renderer.Camera.CurrentMode)
{
case CameraViewMode.Interior:
case CameraViewMode.InteriorLookAhead:
Program.Renderer.Camera.Alignment = TrainManagerBase.PlayerTrain.Cars[TrainManagerBase.PlayerTrain.CameraCar].InteriorCamera ?? TrainManagerBase.PlayerTrain.Cars[TrainManagerBase.PlayerTrain.DriverCar].InteriorCamera ?? new CameraAlignment();
break;
case CameraViewMode.Exterior:
Program.Renderer.Camera.Alignment = Program.Renderer.Camera.SavedExterior;
TrainManagerBase.PlayerTrain.CameraCar = Program.Renderer.Camera.SavedExterior.CameraCar;
break;
case CameraViewMode.Track:
case CameraViewMode.FlyBy:
case CameraViewMode.FlyByZooming:
Program.Renderer.Camera.Alignment = Program.Renderer.Camera.SavedTrack;
Program.Renderer.CameraTrackFollower.UpdateAbsolute(Program.Renderer.Camera.SavedTrack.TrackPosition, true, false);
Program.Renderer.Camera.Alignment.TrackPosition = Program.Renderer.CameraTrackFollower.TrackPosition;
break;
}
Program.Renderer.Camera.Alignment.Zoom = 0.0;
Program.Renderer.Camera.VerticalViewingAngle = Program.Renderer.Camera.OriginalVerticalViewingAngle;
}
#if DEBUG
internal static void CheckForOpenGlError(string Location) {
if (Program.Renderer.ReShadeInUse) return;
var error = GL.GetError();
if (error != ErrorCode.NoError) {
string message = Location + ": ";
switch (error) {
case ErrorCode.InvalidEnum: message += "GL_INVALID_ENUM"; break;
case ErrorCode.InvalidValue: message += "GL_INVALID_VALUE"; break;
case ErrorCode.InvalidOperation: message += "GL_INVALID_OPERATION"; break;
case ErrorCode.StackOverflow: message += "GL_STACK_OVERFLOW"; break;
case ErrorCode.StackUnderflow: message += "GL_STACK_UNDERFLOW"; break;
case ErrorCode.OutOfMemory:
if (IntPtr.Size == 4)
{
message = @"Total memory usage exceeded the 32-bit memory limit.";
Environment.Exit(0);
}
message += "GL_OUT_OF_MEMORY";
break;
case ErrorCode.TableTooLargeExt: message += "GL_TABLE_TOO_LARGE"; break;
default: message += error.ToString(); break;
}
throw new InvalidOperationException(message);
}
}
#endif
}
}