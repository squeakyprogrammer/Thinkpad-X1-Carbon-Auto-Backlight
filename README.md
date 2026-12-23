# Thinkpad X1 Carbon Auto Backlight

A small Windows app that turns the keyboard backlight on in a dark room and off in a bright one.

It shows whether the room reads as bright (1) or dark (2) right now, and lets you choose low or high for dark rooms.

## Requirements

- A ThinkPad with the right camera (see below), on Windows 11
- Lenovo's power management driver, which normally comes with the laptop
- The camera shutter open. When it is closed, every room reads as dark

No admin rights and nothing to install.

## Compatible ThinkPads

Only the X1 Carbon Gen 11 has been tested. The rest is worked out from Lenovo's spec sheets and press reports, checked in December 2026.

| Chance | Models |
|---|---|
| Tested, works | X1 Carbon Gen 11 |
| Likely | X1 Carbon Gen 10, X1 Yoga Gen 7 and 8, X1 Nano Gen 2 and 3 |
| Possible | X1 Carbon Gen 12 and 13, X1 2-in-1 Gen 9 and 10, X1 Fold 16 Gen 1 |

**The camera matters as well as the model.** Lenovo sold these laptops with different cameras, and the app needs the one listed as "MIPI, Computer Vision" on [Lenovo's spec sheets](https://psref.lenovo.com). The same model with another camera probably won't work.

Most other ThinkPads don't have the brightness sensor. To check one, run the app: if the sensor is missing, it says so and leaves the light alone. If it shows a level, turn the room lights off and on to make sure it follows them.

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
