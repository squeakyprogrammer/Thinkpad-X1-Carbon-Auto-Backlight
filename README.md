# Thinkpad X1 Carbon Auto Backlight

A small Windows app that turns the keyboard backlight on in a dark room and off in a bright one.

It shows whether the room reads as bright (1) or dark (2) right now, and lets you choose low or high for dark rooms.

## Requirements

- Made for and tested on a ThinkPad X1 Carbon Gen 11 with the computer vision camera, on Windows 11
- Lenovo's power management driver, which normally comes with the laptop
- The camera shutter open. When it is closed, every room reads as dark

No admin rights and nothing to install.

## Build and run

1. Run `build.cmd`. It uses the C# compiler that comes with Windows.
2. Open `AutoBacklight.exe`.

Closing the window keeps the app running by the clock. Use **Quit app** to stop it.

## How it works

- **Room:** the presence-detection chip beside the camera offers a "Brightness Sensor" to Windows. It reports only two levels, and Lenovo decides where the line is. The app reads that level and never opens the camera itself.
- **Pace:** one reading a second while the window is in front, one a minute otherwise. A change is checked every second and has to hold for 3 seconds before the light follows.
- **Light:** set through Lenovo's `IBMPmDrv` driver. A level you set with Fn+Space stays until the room next changes.

Neither the sensor nor the driver commands are officially documented, so a Lenovo update could stop either from working.

## Remove it

Untick **Start when I sign in to Windows**, choose **Quit app**, then delete the folder.

## Credit

The driver commands were worked out from [auto-backlight-for-thinkpad](https://github.com/pspatel321/auto-backlight-for-thinkpad) by pspatel321.
