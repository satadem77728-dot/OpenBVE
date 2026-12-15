using System;
using LibRender2.Camera;
using LibRender2.Viewports;
using OpenBveApi.Graphics;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenBveApi.Objects;
using OpenBveApi.Routes;
using OpenBveApi.Runtime;

namespace LibRender2.Cameras
{
	public class CameraProperties
	{
		private readonly BaseRenderer Renderer;
		public double ForwardViewingDistance;
		public double BackwardViewingDistance;
		public double ViewingDistance => Math.Max(ForwardViewingDistance, BackwardViewingDistance);
		public double ExtraViewingDistance;
		public bool AtWorldEnd;
		public double HorizontalViewingAngle;
		public double VerticalViewingAngle;
		public double OriginalVerticalViewingAngle;
		public Matrix4D TranslationMatrix;
		public Vector3 AbsolutePosition
		{
			get => absolutePosition;
			set
			{
				if (value == absolutePosition) return;
				Renderer.UpdateVisibility(false);
				absolutePosition = value;
				TranslationMatrix = Matrix4D.CreateTranslation(-value.X, -value.Y, value.Z);
			}
		}
		public Vector3 AbsoluteDirection;
		public Vector3 AbsoluteUp;
		public Vector3 AbsoluteSide;
		public CameraAlignment Alignment;
		public CameraAlignment AlignmentDirection
		{
			get => alignmentDirection;
			set
			{
				Renderer.UpdateVisibility(true);
				alignmentDirection = value;
			}
		}
		public CameraAlignment AlignmentSpeed;
		public double CurrentSpeed;
		public const double InteriorTopSpeed = 5.0;
		public const double InteriorTopAngularSpeed = 5.0;
		public const double ExteriorTopSpeed = 50.0;
		public const double ExteriorTopAngularSpeed = 10.0;
		public const double ZoomTopSpeed = 2.0;

		public CameraViewMode CurrentMode
		{
			get => currentMode;
			set
			{
				if (currentMode == value) return;
				currentMode = value;
				Renderer.UpdateVisibility(true);
			}
		}
		public CameraRestrictionMode CurrentRestriction = CameraRestrictionMode.NotAvailable;
		public CameraAlignment SavedExterior;
		public CameraAlignment SavedTrack;
		public QuadTreeLeafNode QuadTreeLeaf;
		public int TargetCameraCar = -1;
		public int PreviousCameraCar = -1;
		public double CameraCarTransitionTimer = 0.0;
		public bool IsTransitioning = false;
		public (Vector3 Position, Vector3 Direction, Vector3 Up, Vector3 Side, double TrackPosition, CameraAlignment Alignment) ModeTransitionStart;
		public double ModeTransitionTimer = 1.0;
		public const double CameraCarTransitionDuration = 0.4;

		private double shakePhase = 0.0;
		private Vector3 currentShakeOffset = Vector3.Zero;
		private double currentRollShake = 0.0;
		private double smoothedSpeedFov = 0.0;
		private Vector3 absolutePosition;
		private CameraAlignment alignmentDirection;
		private CameraViewMode currentMode;

		internal CameraProperties(BaseRenderer renderer)
		{
			Renderer = renderer;
			alignmentDirection = new CameraAlignment();
			Alignment = new CameraAlignment();
			AlignmentSpeed = new CameraAlignment();
		}

		public void ApplyRealisticCabinShake(double timeElapsed, double trainSpeedMps)
		{
			if (timeElapsed <= 0.0) return;
			double absSpeed = Math.Abs(trainSpeedMps);
			double targetSpeedFov = Math.Max(0.0, Math.Min((absSpeed - 15.0) * 0.0022, 0.085));
			smoothedSpeedFov += (targetSpeedFov - smoothedSpeedFov) * Math.Min(1.0, timeElapsed * 4.0);

			if (CurrentMode == CameraViewMode.Interior || CurrentMode == CameraViewMode.InteriorLookAhead)
			{
				double frequency = 2.5 + absSpeed * 0.48;
				shakePhase += timeElapsed * frequency;
				if (shakePhase > Math.PI * 200.0) shakePhase -= Math.PI * 200.0;

				double intensity = Math.Min(absSpeed / 28.0, 1.35);
				if (absSpeed < 0.2) intensity = 0.0;

				double vertBounce = (Math.Sin(shakePhase * 2.0) * 0.0042 + Math.Sin(shakePhase * 5.3) * 0.0018) * intensity;
				double sideSway = (Math.Cos(shakePhase * 0.85) * 0.0055 + Math.Sin(shakePhase * 1.7) * 0.0022) * intensity;
				double rollSway = Math.Cos(shakePhase * 0.85) * 0.0038 * intensity;

				Vector3 targetOffset = new Vector3(sideSway, vertBounce, 0.0);
				double smoothFactor = Math.Min(1.0, timeElapsed * 12.0);
				currentShakeOffset += (targetOffset - currentShakeOffset) * smoothFactor;
				currentRollShake += (rollSway - currentRollShake) * smoothFactor;

				if (CurrentRestriction != CameraRestrictionMode.On)
				{
					AbsolutePosition += AbsoluteSide * currentShakeOffset.X + AbsoluteUp * currentShakeOffset.Y;
					AbsoluteUp += AbsoluteSide * currentRollShake;
					AbsoluteUp.Normalize();
					AbsoluteSide = Vector3.Cross(AbsoluteDirection, AbsoluteUp);
					AbsoluteSide.Normalize();
				}
			}
			else
			{
				currentShakeOffset = Vector3.Zero;
				currentRollShake = 0.0;
			}

			if (Math.Abs(smoothedSpeedFov) > 0.0001) ApplyZoom();
		}

		public bool PerformRestrictionTest(CameraRestriction Restriction)
		{
			if (CurrentRestriction == CameraRestrictionMode.On)
			{
				Vector3[] p = { Restriction.BottomLeft, Restriction.TopRight };
				Vector2[] r = new Vector2[2];
				for (int j = 0; j < 2; j++)
				{
					p[j].Rotate(AbsoluteDirection, AbsoluteUp, AbsoluteSide);
					double rx = -Math.Tan(Alignment.Yaw) - Alignment.Position.X;
					double ry = -Math.Tan(Alignment.Pitch) - Alignment.Position.Y;
					double rz = -Alignment.Position.Z;
					p[j] += rx * AbsoluteSide + ry * AbsoluteUp + rz * AbsoluteDirection;
					double ez = AbsoluteDirection.X * p[j].X + AbsoluteDirection.Y * p[j].Y + AbsoluteDirection.Z * p[j].Z;
					if (ez == 0.0) return false;
					double ex = AbsoluteSide.X * p[j].X + AbsoluteSide.Y * p[j].Y + AbsoluteSide.Z * p[j].Z;
					double ey = AbsoluteUp.X * p[j].X + AbsoluteUp.Y * p[j].Y + AbsoluteUp.Z * p[j].Z;
					r[j].X = ex / (ez * Math.Tan(0.5 * HorizontalViewingAngle));
					r[j].Y = ey / (ez * Math.Tan(0.5 * VerticalViewingAngle));
				}
				return r[0].X <= -1.0025 && r[1].X >= 1.0025 && r[0].Y <= -1.0025 && r[1].Y >= 1.0025;
			}
			if (CurrentRestriction == CameraRestrictionMode.Restricted3D)
			{
				Vector3[] p = { Restriction.BottomLeft, Restriction.TopRight };
				for (int j = 0; j < 2; j++)
				{
					p[j].Rotate(AbsoluteDirection, AbsoluteUp, AbsoluteSide);
					double rx = -Math.Tan(Alignment.Yaw) - Alignment.Position.X;
					double ry = -Math.Tan(Alignment.Pitch) - Alignment.Position.Y;
					double rz = -Alignment.Position.Z;
					p[j] += rx * AbsoluteSide + ry * AbsoluteUp + rz * AbsoluteDirection;
				}
				if (AlignmentDirection.Position.X > 0 && AbsolutePosition.X >= Restriction.AbsoluteTopRight.X) return false;
				if (AlignmentDirection.Position.X < 0 && AbsolutePosition.X <= Restriction.AbsoluteBottomLeft.X) return false;
				if (AlignmentDirection.Position.Y > 0 && AbsolutePosition.Y >= Restriction.AbsoluteTopRight.Y) return false;
				if (AlignmentDirection.Position.Y < 0 && AbsolutePosition.Y <= Restriction.AbsoluteBottomLeft.Y) return false;
				if (AlignmentDirection.Position.Z > 0 && AbsolutePosition.Z >= Restriction.AbsoluteTopRight.Z) return false;
				if (AlignmentDirection.Position.Z < 0 && AbsolutePosition.Z <= Restriction.AbsoluteBottomLeft.Z) return false;
			}
			return true;
		}

		public bool PerformProgressiveAdjustmentForCameraRestriction(ref double Source, double Target, bool Zoom, CameraRestriction Restriction)
		{
			if ((CurrentMode != CameraViewMode.Interior && CurrentMode != CameraViewMode.InteriorLookAhead) || (CurrentRestriction != CameraRestrictionMode.On && CurrentRestriction != CameraRestrictionMode.Restricted3D))
			{
				Source = Target;
				return true;
			}
			double best = Source;
			const int Precision = 8;
			double a = Source;
			double b = Target;
			Source = Target;
			if (Zoom) ApplyZoom();
			if (PerformRestrictionTest(Restriction)) return true;

			double x = 0.5 * (a + b);
			bool q = true;
			for (int i = 0; i < Precision; i++)
			{
#pragma warning disable IDE0059
				Source = x;
#pragma warning restore IDE0059
				if (Zoom) ApplyZoom();
				q = PerformRestrictionTest(Restriction);
				if (q) { a = x; best = x; }
				else { b = x; }
				x = 0.5 * (a + b);
			}
			Source = best;
			if (Zoom) ApplyZoom();
			return q;
		}

		public void AdjustAlignment(ref Vector3 Source, Vector3 Direction, ref Vector3 Speed, double TimeElapsed, bool Zoom = false, CameraRestriction? Restriction = null)
		{
			AdjustAlignment(ref Source.X, Direction.X, ref Speed.X, TimeElapsed, Zoom, Restriction);
			AdjustAlignment(ref Source.Y, Direction.Y, ref Speed.Y, TimeElapsed, Zoom, Restriction);
			AdjustAlignment(ref Source.Z, Direction.Z, ref Speed.Z, TimeElapsed, Zoom, Restriction);
		}

		public void AdjustAlignment(ref double Source, double Direction, ref double Speed, double TimeElapsed, bool Zoom = false, CameraRestriction? Restriction = null)
		{
			if ((Direction == 0.0 && Speed == 0.0) || TimeElapsed == 0.0) return;
			if (Direction == 0.0)
			{
				double d = (0.04 + 6.5 * Math.Abs(Speed)) * TimeElapsed;
				if (Speed >= -d && Speed <= d) Speed = 0.0;
				else Speed -= Math.Sign(Speed) * d;
			}
			else
			{
				double t = Math.Abs(Direction);
				double d = ((1.35 - 1.0 / (1.0 + 0.03 * Math.Abs(Speed)))) * TimeElapsed;
				Speed += Direction * d;
				if (Speed < -t) Speed = -t;
				else if (Speed > t) Speed = t;
			}

			if (Restriction != null)
			{
				double x = Source + Speed * TimeElapsed;
				if (!PerformProgressiveAdjustmentForCameraRestriction(ref Source, x, Zoom, (CameraRestriction)Restriction)) Speed = 0.0;
			}
			else
			{
				Source += Speed * TimeElapsed;
			}
		}

		public void ApplyZoom()
		{
			double speedBoost = (CurrentMode == CameraViewMode.Interior || CurrentMode == CameraViewMode.InteriorLookAhead) ? smoothedSpeedFov : 0.0;
			VerticalViewingAngle = OriginalVerticalViewingAngle * Math.Exp(Alignment.Zoom + speedBoost);
			if (VerticalViewingAngle < 0.001 || VerticalViewingAngle > 1.55)
			{
				VerticalViewingAngle = VerticalViewingAngle < 0.001 ? 0.001 : 1.55;
				Alignment.Zoom = Math.Log(VerticalViewingAngle / OriginalVerticalViewingAngle) - speedBoost;
			}
			Renderer.UpdateViewport(ViewportChangeMode.NoChange);
		}

else
{
if (AtWorldEnd) break;
AlignmentDirection.TrackPosition = ExteriorTopSpeed * motion;
}
break;
case Translations.Command.CameraMoveBackward:
if (CurrentMode == CameraViewMode.Interior || CurrentMode == CameraViewMode.InteriorLookAhead || CurrentMode == CameraViewMode.Exterior)
{
s = CurrentMode == CameraViewMode.Interior || CurrentMode == CameraViewMode.InteriorLookAhead ? InteriorTopSpeed : ExteriorTopSpeed;
AlignmentDirection.Position.Z = -s * motion;
}
else AlignmentDirection.TrackPosition = -ExteriorTopSpeed * motion;
break;
case Translations.Command.CameraMoveLeft:
s = CurrentMode == CameraViewMode.Interior || CurrentMode == CameraViewMode.InteriorLookAhead ? InteriorTopSpeed : ExteriorTopSpeed;
AlignmentDirection.Position.X = -s * motion;
break;
case Translations.Command.CameraMoveRight:
s = CurrentMode == CameraViewMode.Interior || CurrentMode == CameraViewMode.InteriorLookAhead ? InteriorTopSpeed : ExteriorTopSpeed;
AlignmentDirection.Position.X = s * motion;
break;
case Translations.Command.CameraMoveUp:
s = CurrentMode == CameraViewMode.Interior || CurrentMode == CameraViewMode.InteriorLookAhead ? InteriorTopSpeed : ExteriorTopSpeed;
AlignmentDirection.Position.Y = s * motion;
break;
case Translations.Command.CameraMoveDown:
s = CurrentMode == CameraViewMode.Interior || CurrentMode == CameraViewMode.InteriorLookAhead ? InteriorTopSpeed : ExteriorTopSpeed;
AlignmentDirection.Position.Y = -s * motion;
break;
}
}
public void Rotate(Translations.Command rotationDirection, double rotation)
{
double s;
switch (rotationDirection)
{
case Translations.Command.CameraRotateLeft:
s = CurrentMode == CameraViewMode.Interior || CurrentMode == CameraViewMode.InteriorLookAhead ? InteriorTopAngularSpeed : ExteriorTopAngularSpeed;
AlignmentDirection.Yaw = -s * rotation;
break;
case Translations.Command.CameraRotateRight:
s = CurrentMode == CameraViewMode.Interior || CurrentMode == CameraViewMode.InteriorLookAhead ? InteriorTopAngularSpeed : ExteriorTopAngularSpeed;
AlignmentDirection.Yaw = s * rotation;
break;
case Translations.Command.CameraRotateUp:
s = CurrentMode == CameraViewMode.Interior || CurrentMode == CameraViewMode.InteriorLookAhead ? InteriorTopAngularSpeed : ExteriorTopAngularSpeed;
AlignmentDirection.Pitch = s * rotation;
break;
case Translations.Command.CameraRotateDown:
s = CurrentMode == CameraViewMode.Interior || CurrentMode == CameraViewMode.InteriorLookAhead ? InteriorTopAngularSpeed : ExteriorTopAngularSpeed;
AlignmentDirection.Pitch = -s * rotation;
break;
case Translations.Command.CameraRotateCCW:
if ((CurrentMode != CameraViewMode.Interior && CurrentMode != CameraViewMode.InteriorLookAhead) || CurrentRestriction != CameraRestrictionMode.On)
{
s = CurrentMode == CameraViewMode.Interior || CurrentMode == CameraViewMode.InteriorLookAhead ? InteriorTopAngularSpeed : ExteriorTopAngularSpeed;
AlignmentDirection.Roll = -s * rotation;
}
break;
case Translations.Command.CameraRotateCW:
if ((CurrentMode != CameraViewMode.Interior && CurrentMode != CameraViewMode.InteriorLookAhead) || CurrentRestriction != CameraRestrictionMode.On)
{
s = CurrentMode == CameraViewMode.Interior || CurrentMode == CameraViewMode.InteriorLookAhead ? InteriorTopAngularSpeed : ExteriorTopAngularSpeed;
AlignmentDirection.Roll = s * rotation;
}
break;
}
}
}
}