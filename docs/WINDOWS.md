# How the Windows version differs

Cumba for Windows follows the Mac app's spec (feature names, theme files, panel behavior). This page lists only what works differently on Windows, and why.

## The notch

- **Two windows.** The notch is drawn by a click-through window (fill, shadow, neon edge) with the interactive window right above it. The interactive window has a region the size of the shape, so clicks outside the shape reach the app below. One window can't do both: a window region also cuts off what is drawn, so the shadow and the glow would end at the shape's edge.
- **Soft shadow.** A composition `DropShadow` inside a layer turned the whole see-through layer black, so the shadow is a stack of thin bands with a Gaussian falloff (the Mac's black at 45 %, radius 18, 8 down).
- **All content.** WinUI treats a window's top 32 pixels as a title bar. The notch answers every hit test as content and skips the caption painting, so a press near the top edge never starts a window drag.
- **Never takes focus.** The notch windows don't activate on click. The tray menu has to be in front while it is open; when it closes, the app that was in front gets the keyboard back.
- **Full screen.** "Hide in full screen apps" is on by default (off on the Mac): an always-on-top window over a borderless full-screen game can get in the way of how it draws.

## Themes

- **Glass.** Windows has no Liquid Glass. The two glass materials are a flat see-through fill (82 %, the Mac's Reduce Transparency color); with Windows "Transparency effects" off they are opaque.
- **Fonts.** Default is Segoe UI Variable; Rounded is Nunito, bundled with the app (SIL Open Font License); Monospaced is Cascadia Mono; Serif is Sitka Text.
- **High contrast.** The hairline turns into a clear outline and the palm trees are left out, as with the Mac's Increase Contrast.

## Settings

- The window looks like Windows 11 Settings: pages on the left, cards on the right, a search box.
- Pages for now: General, Appearance, Behavior. The tab editor (pick a tab, add, remove, name, symbol) sits under Tabs on the Appearance page until the Widgets page arrives.
- Not yet on Windows: the width beside the notch and the volume and brightness color (they belong to the indicators), and the widget style.
- Import and Export use the classic Open and Save dialogs. The newer pickers fail in an app running elevated, which is how every app runs while UAC is off.

## Tray icon

- The icon sits in the notification area and follows the taskbar's light or dark look; paused, it is dimmed.
- Its menu (Settings…, Pause, Reset Panel, Quit Cumba), also on a right-click on the notch, is a WinUI menu, so it looks like Windows 11's menus and follows light and dark mode (a dark Win32 menu would need undocumented calls). It opens in a transparent one-pixel window under the pointer, because a menu needs a window in front. Its fill is solid, the one Windows uses with transparency effects off: in its own window the in-app acrylic would show the desktop unblurred.

## Starting

- **First start:** the panel opens for four seconds and Windows shows a notice from the tray icon: "Try it: rest the pointer on the notch".
- **A second start** brings the running Cumba's Settings forward. If the first is still starting (the first start of an unpacked folder can be slow while Windows checks every file), Settings comes once it's up.
- **If Cumba can't start,** a message box says so and gives the log's path, and the process ends, so the next start isn't blocked by a copy without a window.

## Text

Every string comes from the Mac app's approved translations. Four exist only on Windows, each approved in all five languages first (`tools/windows-strings.json`): the Settings window title, the menu item that opens it, the General page summary and the Panel Size note.

## Known issues

- A pointer placed on the closed notch by a program (`SetCursorPos`), without moving, doesn't open it until it moves: Windows sends no input for such a jump, to the notch or its child windows. A real mouse that lands on the notch in one move opens it (100 of 100 in the VM); the Faz 1 harness placed the cursor.
- Searching inside an open combo box through UI Automation keeps WinUI's UI thread busy until the app quits. Opening and picking with the mouse or keyboard is fine.
