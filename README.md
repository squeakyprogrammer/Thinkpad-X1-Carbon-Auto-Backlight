# Thinkpad X1 Carbon Auto Backlight

A small Windows app that turns the keyboard backlight on in a dark room and off in a bright one, or on and off at times you set.

It shows whether the room reads as bright (1) or dark (2) right now, and lets you choose low or high for when the light is on.

## Requirements

- A ThinkPad on Windows 11, with the right camera (see below) if you want it to follow the room
- Lenovo's power management driver, which normally comes with the laptop
- The camera shutter open, to follow the room. When it is fully closed, every room reads as dark
- Windows and your apps in dark mode, to follow the room more reliably (see [Room or set times](#room-or-set-times))

No admin rights and nothing to install.

**The camera light stays off.** The app does not use the normal camera. It reads a separate brightness sensor beside it, so the "camera in use" light does not come on and no pictures are taken.

## Compatible ThinkPads

This is about following the room. Set times don't use the camera or the sensor, so they may work on other ThinkPads with a backlit keyboard and Lenovo's driver, but that hasn't been tested.

Only the X1 Carbon Gen 11 has been tested. The likely models are the others on [Lenovo's list for this chip's software](https://download.lenovo.com/pccbbs/mobiles/n3acv43w.html). The possible ones are worked out from Lenovo's spec sheets. Checked in December 2026.

| Chance | Models |
|---|---|
| Tested, works | X1 Carbon Gen 11 |
| Likely | X1 Carbon Gen 10, X1 Yoga Gen 7 and 8, X1 Nano Gen 2 and 3 |
| Possible | X1 Carbon Gen 12 and 13, X1 2-in-1 Gen 9 and 10, X1 Fold 16 Gen 1 |

**The camera matters as well as the model.** Lenovo sold these laptops with different cameras, and the app needs the one listed as "MIPI, Computer Vision" on [Lenovo's spec sheets](https://psref.lenovo.com). The same model with another camera probably won't work.

Most other ThinkPads don't have the brightness sensor. To check one, run the app: if the sensor is missing, it says so and leaves the light alone. If it shows a level, turn the room lights off and on to make sure it follows them.

## Download and run

1. Download [AutoBacklight.exe](https://github.com/squeakyprogrammer/Thinkpad-X1-Carbon-Auto-Backlight/releases/latest/download/AutoBacklight.exe).
2. Move it to a folder where it can stay, then open it.
3. Tick **Start when I sign in to Windows** if you want it to run all the time.

The app isn't signed, so Windows may warn you the first time you open it. If you'd rather not trust the download, build it yourself.

Closing the window keeps the app running by the clock. Use **Quit app** to stop it.

## Room or set times

Under **Turn the light on**, choose one:

- **In dark rooms:** follows the brightness sensor. Best if you move between rooms. It works best with Windows and your apps in dark mode, because the sensor seems to go by whether it can see your face, not by how bright the room is. A bright screen lights your face, so a dark room can read as bright.
- **At set times:** on and off at the times you enter, every day. The hours can run past midnight, like 17:00 to 08:00. The sensor is not used.

## Adjust what counts as dark

If dim rooms read as bright, close the camera shutter part-way. The sensor then sees less light and calls a room dark sooner.

1. Sit in a room that is just dark enough for you to want the light on.
2. Choose **In dark rooms** and keep the app window in front, so it checks every second.
3. Close the shutter slowly until the app says **Dark room**, then leave it there.
4. Go into a bright room and check that it still says **Bright room**. If it doesn't, open the shutter slightly.

**The adjustment is very fine.** The shutter slides a long way, but only a small part of that takes the sensor from always bright to always dark. Move it a tiny bit at a time and give the app a few seconds to catch up.

The shutter covers the camera too, so open it fully for video calls.

## Build it yourself

Choose **Quit app** first if the app is running, because Windows can't replace the file while it's open. Then run `build.cmd`. It makes `AutoBacklight.exe` with the C# compiler that comes with Windows.

## How it works

- **Room:** the presence-detection chip beside the camera offers a "Brightness Sensor" to Windows. It reports only two levels: 1 when it can see well enough, such as a visible face, and 2 when it is too dark or the shutter is closed. This is worked out from testing, not from Lenovo's documentation, and there is no known setting for the line between them. The shutter can shift it (see [Adjust what counts as dark](#adjust-what-counts-as-dark)). The app reads that level and never opens the camera itself.
- **Window:** always dark, so it doesn't light your face. The drawn keys light up when the real keyboard light is on.
- **Pace:** one reading a second while the window is in front and for 10 seconds after unlocking or waking, one a minute otherwise. A change is checked every second and has to hold for 3 seconds before the light follows.
- **Set times:** the clock is checked at the same pace, so the light can switch up to a minute late.
- **Light:** set through Lenovo's `IBMPmDrv` driver. A level you set with Fn+Space stays until the room next changes or the next set time.

Neither the sensor nor the driver commands are officially documented, so a Lenovo update could stop either from working.

## Remove it

Untick **Start when I sign in to Windows**, choose **Quit app**, then delete `AutoBacklight.exe`. To remove its saved settings too, delete the registry key `HKEY_CURRENT_USER\Software\AutoBacklight`.

## Credit

The driver commands were worked out from [auto-backlight-for-thinkpad](https://github.com/pspatel321/auto-backlight-for-thinkpad) by pspatel321. What the sensor levels mean draws on the notes in [x1c11-ir-camera](https://github.com/eunwoo1104/x1c11-ir-camera) by eunwoo1104.
