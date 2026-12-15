using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using System.Threading.Tasks;

namespace OpenBve
{
    [Activity(
        Label = "OpenBVE Realistic",
        MainLauncher = true,
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden,
        ScreenOrientation = ScreenOrientation.Landscape
    )]
    public class MainActivity : Activity
    {
        protected override void OnCreate(Bundle savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            Window?.AddFlags(WindowManagerFlags.KeepScreenOn);

            if (Build.VERSION.SdkInt >= BuildVersionCodes.M)
            {
                RequestPermissions(new[]
                {
                    Android.Manifest.Permission.ReadExternalStorage,
                    Android.Manifest.Permission.WriteExternalStorage
                }, 100);
            }

            Task.Run(() =>
            {
                Program.StartAndroid(new string[] { });
            });
        }
    }
}
