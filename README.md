# MCPETS

A little 3D arctic fox for your Windows desktop. He roams along the taskbar, follows your cursor, looks up when you type, and curls up with floating Zs after 30 seconds of inactivity.

## Run the pet

On Windows, download or clone this repository and double-click **Start Arctic Fox Pet.vbs**. Keep the launcher, executable, and `assets` folder together. The fox stays above your windows and lets you keep typing in your current app. To close him, right-click the fox and choose **Exit**.

## Interactions

| Action | What the fox does |
| --- | --- |
| Hover or move the pointer nearby | Looks over and may chase for a short burst |
| Click | Leans in for a pet |
| Double-click | Hops in place |
| Click and drag | Lets you move him, then drops back down |
| Type | Pauses roaming and looks toward the caret or active window |
| Right-click | Opens controls for berries, naps, play, and roaming |

Give him a sweet berry from the menu to see a happy hop. **Stay here with me** keeps him in one spot. Mouse movement, clicks, and typing wake him from a nap.

Typing reactions use key-down timing and the caret or window position. The fox does not read what you type. You can turn off **React to typing activity** in the menu.

## Build from source

MCPETS uses C#, WPF 3D, and Windows APIs. **Build.ps1** uses the Windows .NET Framework compiler.

Close the running fox before rebuilding. From the repository folder, run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1
```

The build writes `MCArcticFoxPet-Deluxe.exe` to the repository root.
