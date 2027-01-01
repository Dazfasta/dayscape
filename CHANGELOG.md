# Changelog

## 0.1.23

- **Linux (GNOME): the wallpaper lines up when your screens have different scaling** (for example 150 % on one and 200 % on the other). Before, a picture could be cut off or end up in the wrong place. Thanks to TechMechanik for the fix

## 0.1.22

- **Windows: the window looks right when Windows enlarges things (125 %, 150 %, 175 % …).** The text grew but nothing around it did, so symbols were cut off and lines sat on top of each other. Now everything grows together, in every window
- Windows: a bigger preview on small screens
- **Mac: a new landscape is on your screen within seconds here too**, and downloads carry on where they stopped (see 0.1.20 and 0.1.21). A picture you
  stopped at stays the same when the rest is here
- Windows: settings are behind a gear at the top right again. The side panel is gone, so the wallpapers get all of the window

## 0.1.21

- **A new landscape is on your screen within seconds.** The first six 8K pictures come first (about 36 MB instead of the whole download): the one for right now, and the rest of the day around it
- The other pictures come in the background and take over by themselves, also if you close the window. The card shows how far it is
- A picture you stopped at stays the same when the rest is here

## 0.1.20

- **Downloads no longer look stuck at 0 %.** The card says what is happening: connecting, how many MB are here, or that the connection is gone
- **A download carries on where it stopped**, also after a restart. Before, a short break in the connection meant starting over
- **The landscape you click comes first.** Landscapes that renew themselves in the background pause until yours is here
- Several connections at once, which helps where each one is slow
- Clicking a landscape that is already being fetched in the background shows how far it is, instead of waiting at 0 %
- Dayscape says so before it starts if there isn't enough space on the disk
- The pictures are the same as before, in 8K

## 0.1.19

- Mac: the preview no longer lags a step behind the line
- Linux: Quit at the top-bar icon now closes the window too
- Linux: opening Dayscape after Quit brings the icon back
- Six landscapes – Pyramids, Fuji, Canyon, Angkor Wat, Victoria Falls and Maja – have a sun that rises on the right and sets on the left
- Light and shadows in all twelve now follow the sun: from the right in the morning, from the left in the evening
- The nights are a little bluer
- The sun can be switched off, like the moon – in Settings or per screen with a right-click
- The sun goes behind mountains, roofs and trees, with soft rays as it slips away
- Landscapes with older pictures now get the new ones by themselves – no button to press
- **Your desktop follows the slider.** While you drag, the wallpaper itself changes with your hand, not only the preview. When you let go it stays right
  there, at once. Windows already did this; now Linux (GNOME) and Mac do too
- **Scrolling never moves the slider.** The wheel scrolls the page, also when the pointer happens to be over the slider
- The preview keeps up with your hand: the day's pictures are made ready when the pointer gets near the slider, and nothing fades while you drag

## 0.1.18

- Windows: a new look. A menu to the left as in Windows' own Settings, the landscapes on cards that fill the window, and the settings in the same window.
- Windows: the window takes its colours from your wallpaper, on Windows 10 too, also while you drag through the day or play it. It can be turned off under Appearance.
- Windows: playing the day and dragging through it take half the processor they used to, and the clock no longer shows a faint double while the day plays
- Linux: **much lighter.** The window uses about 60 MB of memory however long you browse (it could grow past 400), and playing the day takes a tenth of
  the processor it used to
- Linux: the ring around the picture that is on screen fits it exactly

## 0.1.17

- Linux: **another landscape no longer shows up for a moment after you log in.** With different landscapes on your screens, Dayscape could start before
  the desktop did and fall back on an old choice. It now remembers your screens, and if it can't tell them apart it leaves your wallpaper as it is
- KDE: **the lock screen no longer loses the top of the picture** when your screens have different shapes, also when Dayscape leaves one of them alone.
  Thanks to stanrc85 for reporting it
- KDE: "Lock screen too" now also works when the lock screen showed a plain colour or the picture of the day. You get that back when you switch it off
- KDE and Windows: **the right picture after sleep.** Dayscape could show yesterday evening's landscape for hours after the computer woke up
- KDE and Windows: if the desktop isn't ready when Dayscape starts, it tries again within seconds instead of waiting for the next picture
- Windows: a lock screen that doesn't take the picture gets a second try, and Settings tells you if Windows says no
- A settings file damaged by a power cut no longer resets everything: the choices before the last one are kept as a copy
- A screen keeps its own landscape while the other ones are switched off, and a new screen gets one you already use

## 0.1.16

- **Mac: the picture before you log in is the right one.** macOS sometimes stops saving it for a whole day, so you could meet
  the afternoon in the middle of the night. Dayscape now notices that and gets macOS going again

## 0.1.15

- Windows: **the lock screen shows your landscape too, from the start.** Rather not? Switch off **Lock screen too** in Settings, and what you
  had comes back – also Windows Spotlight, which used to stay off. Already switched it off yourself? Then it stays off
- **Dark mode is one simple choice** for the window: follow the device, on or off. "Dark style at night", which turned the whole computer dark
  at sunset, is gone. If you had it on, your computer gets its light look back
- **Uninstall Dayscape** is a button in Settings on Linux and macOS too: the app, its themes and its settings go, and your old wallpaper comes back.
  Your own photos are not touched
- Clearer Swedish texts

## 0.1.14

- Windows: **the desktop follows the slider while you drag**, at once. Before, the wallpaper waited until you had let go for a while, and
  then for an 8K picture
- Windows: **click on one of the day's pictures and the wallpaper stays there.** It used to be only a look in the window, and a double-click
  sent the slider back to now. **Automatic** follows the sun again
- Windows: the slider's knob stays under the pointer

## 0.1.13

- **One screen day, the other night.** Click on a screen and drag the slider: only that screen changes, and it stays there. The others go on
  as they were, also with the same landscape on both. **Automatic** lets go of just the chosen screen, and the slider remembers each one's time
- Windows: **the wallpaper stays where you let go of the slider**, as it already did on Linux and Mac. Automatic brings it back to the sun
- Windows and Linux: **with one screen, right-click the preview to hide or show the moon.** It only worked with two screens or more
- Mac and Windows: stop at night and the moon stays in the picture
- Linux: clicking on a screen after "Same on all screens" no longer brings back the landscape it had before
- Mac: **close, minimise and maximise are easy to hit.** They look as usual, and grow on a pane of glass when the pointer is on them. A click
  that misses no longer picks the landscape underneath
- Mac: **no more hidden copies.** macOS keeps a copy of every picture it is given as a wallpaper, and Dayscape gave it a new one every few
  minutes. Now it gets a few small ones that are used again, and Dayscape draws the desktop itself, in full sharpness
- Mac: the lock screen follows the time of day with those pictures, without the moon

## 0.1.12

- **The moon sits in a different place on each screen.** The same landscape on two screens or more used to show the same moon in the same
  spot, like one picture copied. Now each screen has its own part of the sky: further left on the left screen, further right on the right
  one, with the glints in the water below it. The phase and the size are the same. Hide it on a screen with a right-click, as before.
- **Mac: Dayscape starts with your Mac by default**, as it already does on Windows and Linux. Before, the picture from last time could stay
  until you opened the app. Rather not? Switch off **Start at login** at the bottom of the window.

## 0.1.11

- **Light in the night in Angkor Wat and Petra.** Angkor Wat's towers are lit from below in soft gold, as in real life, and you see them in
  the water too. In Petra a faint torch burns far inside. It comes on slowly at dusk and goes out in the morning, and it is dim enough to
  work in front of all night. Already have them? Press **New pictures** on the card; until then they are called "(old)" and work as before.

## 0.1.10

- **New theme every day: a different one on each screen.** With two screens or more, every screen gets its own landscape each morning.
  Want the same one everywhere? Switch off **Different on each screen** under it in the settings.
- Linux: choosing a landscape yourself now also shows in the settings that the daily pick is off.

## 0.1.9

- **Two new landscapes: Petra and Angkor Wat.** The Treasury between dark cliffs, and the temple that mirrors itself in the water. In
  Angkor Wat the sun comes up behind the roofs in the morning and goes down there in the evening, and you see it in the water too. Both in
  8K, 95 pictures each, with the real moon. That makes twelve.
- **Softer nights in the other ten.** The nights lean to blue and violet instead of grey. Lights, flowers and northern lights keep their
  colours. Already have one? Press **New pictures** on its card if you want it; until then it is called "(old)" and works as before.

## 0.1.8

- **Ten landscapes, all with new pictures.** New: **Maja**, **Victoria Falls**, **Everbay** and the **Great Wall**. Fuji, Oasis, Fjord,
  Canyon, Winter Lake and Pyramids are made anew: sharper, richer in detail and with more natural colours, in 8K. Already have one? Press
  **New pictures** on its card; until then it is called "(old)". The landscapes are made by Dayscape with AI.
- **Dayscape for Mac.** For Intel and Apple silicon, macOS 13 or later. The same landscapes and the same light, your own photos and `.heic`
  files, a landscape for each screen, dark at night, eight languages, and updates inside the app.
- **Windows: a soft fade when you choose a landscape.** The picture used to jump. It is also made several times faster, so there is nothing to wait for.
- **Browsing is soft too.** Choose another landscape or time of day and the pictures in the window fade over, on Linux, Windows and Mac.
- **The real moon.** When the moon is up where you live, it is up in your landscape too, with the shape it has that day: thin, half or
  full. Barely there in the blue sky when it is up in the daytime, bright at night with its light on the water. Nights without a moon are a little
  darker. All worked out on your own computer, on Linux, Windows and Mac. Fjord and Winter Lake have northern lights instead.
- **It wanders.** Through the night the moon moves in a low arc from left to right (the other way south of the equator), and its light on the
  water goes with it.
- **Near, far and red.** The moon is a little bigger when it is close to the Earth and smaller when it is far away. On nights with a total
  eclipse that can be seen where you live, it is a **blood moon**.
- **The moon has a switch.** Right-click a screen to hide it on just that one, or use the switch in Settings for all of them. The texts that show when you hover explain more, too.
- **Add Picture** at the bottom of the window: the card with the plus makes a landscape of your own pictures, and yours are kept there.
- **A new preview.** Your screens look like real screens, whatever their sizes, in front of the same light. Press play to see the
  whole day in ten seconds. Click a screen to choose its landscape, right-click it for the rest.
- **Windows: a landscape of its own for each screen**, like on Linux
- **Quiet while you play.** When a game or a film fills the screen, Dayscape waits with the next picture and catches up afterwards.
- **Quit keeps the wallpaper.** Quit on the icon by the clock only closes Dayscape. Your old wallpaper comes back when you turn Dayscape off in
  Settings or uninstall it.
- Donate sits at the top of the window, and on Linux Dayscape is turned off in Settings
- **Leave a screen alone.** Got several screens? Settings now has a switch for each one: switched on, it keeps its own wallpaper and Dayscape only changes the others. On GNOME you can also pick another picture for it.
- **Choosing a landscape is instant.** The picture for right now is shown at once, the rest of the day is made quietly afterwards (Linux).
- **Linux: the daily update works again.** The wallpaper's times are now worked out anew every day by themselves, also when you never open the window.
- **Windows: a real installation.** Open the downloaded file and press Install. Dayscape is then in the Start menu under All apps and in
  Windows' list of installed apps, where it can be uninstalled too. Still no admin rights.
- **Windows: the same settings as on Linux**, all behind the gear: find my location, icon by the clock, new theme every day, lock screen,
  dark style at night, picture size, accent colour from the picture, space used, style and language. Every change works right away.
- **Windows: themes in categories** like on Linux: Dayscape Originals first, then macOS by version, then your own
- **Windows: faster and smoother.** The window opens quicker with themes in it, pictures load without holding it up, and corners and help
  texts look better
- Windows: turning Dayscape off or uninstalling gives back your colours and lock screen as well as your wallpaper, also a wallpaper that
  another program had set
- **Only Dayscape's own landscapes in the list.** Apple's wallpapers and the anime and game themes are gone from it. If you have
  downloaded one, you keep it, and you can still add a wallpaper file from your own Mac (`.heic`).

## 0.1.7

- **The light now moves like the real sun.** Dayscape's six landscapes have 116 pictures each instead of nine, all drawn new in 8K. The
  first light touches the tops, the shadows glide across the land during the day, and at night the moonlight does the same.
- **Made for where you live:** your sunrise, your sunset and how high your sun gets. A low, golden light all day in a northern winter,
  long bright days in summer, and it works at the equator, in the far north and in the south too.
- **No more double shadows.** In a slow fade you could see the old and the new shadows on top of each other. Now the pictures lie so
  close that it looks like one movement. Other themes: when the light changes side, the switch takes a moment instead of an hour.
- **Already have one of the landscapes?** Its card has a **New pictures** button. It downloads inside the app and stays where you use it.
  The downloads are bigger than before, see the size on each card.
- The row under the slider shows nine moments of the day. The landscape itself uses all its pictures in between.
- Making the day's pictures shows how far it has come, and choosing another theme meanwhile starts over at once
- Windows: fades open each big picture once instead of at every step, so they take much less work

## 0.1.6

- **Dayscape's own landscapes:** Oasis, Fjord, Canyon, Winter Lake, Fuji and Pyramids. Nine pictures each in 8K, drawn for every
  time of day. Click one and it downloads inside the app.
- **Feedback** inside the app: write what is good, wrong or missing and press Send. No account needed.
- **Donate:** Dayscape is free. If you want to give something back, there is a Donate button (Linux: the menu, Windows: Settings)
- The old Dunes theme is gone (if you use it, you keep it)
- Dayscape's own themes show every picture every day. A low winter sun no longer skips morning, midday and afternoon.
- Linux: fewer notices – only when something went wrong or takes a while
- Linux: switching between All screens and one screen no longer makes the window's contents change size
- Linux: dragging the time slider always changes the preview, also when a picture was locked. Letting go keeps that time.
- Windows: the app is 6 MB smaller, and tells you what to do the first time you open it

## 0.1.5

- **Anime and games, all inside the app:** 12 themes – Lofi Girl, Tokyo Street, Outset Island, Cyberpunk City, Firewatch and more.
  Click one and it downloads, with progress, and is ready to use. No web page any more.
- **Real previews** of Beach, Cliffs, Lake and Desert instead of sketches
- Windows: the previews of themes you hadn't downloaded could be blank every time but the first – fixed
- **Update from Settings:** one button that looks for a new version, downloads it and restarts Dayscape (Windows and Linux)
- Windows: the time slider shows the colours of the sky from your sunrise to your sunset, and the knob glides
- **Your own pictures:** drop them into the window (or press **+** in the row of pictures). **Automatic** spreads them from sunrise
  to night, and you drag them into the order you want. **My own times** lets you type when each one comes on.
- The **Now** button is called **Automatic**, and explains itself when you point at it
- Windows: looks for a new version every time it starts and every few hours, instead of once a day

## 0.1.4

### New
- **Beach, Cliffs, Lake and Desert** – Apple's drawn Big Sur landscapes are in the theme list, with 8 pictures each for every
  time of day, in full 6K. They are downloaded straight from Apple's server when you click one.
- **Anime and games:** popular dynamic wallpapers such as Your Name, Lofi Girl and Firewatch, with previews. A click opens the
  theme's page in your browser; Dayscape picks up the file when you come back.

### Windows
- You can now add `.heic` wallpapers from a Mac. Nothing to install: the reader comes inside Dayscape.exe
  (uses libheif and libde265, LGPL-3.0 – built by `windows/heif/build.sh`).

### Linux
- Ubuntu, Linux Mint, Debian and openSUSE: Dayscape's own wallpapers, your own `.heic` files and the city search now work –
  the packages were missing a few parts they need, and Ubuntu 24.04 has another name for the tool that opens `.heic` pictures.
- Fedora and openSUSE can't open your own `.heic` files without an extra decoder; Dayscape now says which one to install.
  Beach, Cliffs, Lake and Desert need it too; the other macOS wallpapers in the gallery work without it.

## 0.1.3

### Linux
- The background helper (top-bar icon) is rewritten in C: about 7 MB of memory instead of 36. It takes over by itself after updating.
- The helper sleeps completely between changes – it doesn't wake the processor, so it doesn't cost battery.
- KDE Plasma 6: the wallpaper now fits again when you plug in a screen or change the resolution.
- On processors other than x86-64, or without a compiler when using `install.sh`, the Python helper is used as before.

## 0.1.2

### Windows
- New Windows 11 look: follows your light or dark mode and your accent colour, rounded corners, Mica title bar.
- Modern buttons, slider, switch and drop-down; settings as rounded cards like in Windows Settings.
- Tray and right-click menus in the Windows 11 style.
- Apple's macOS wallpapers in 6K (Tahoe, Sequoia, Sonoma, Ventura, Monterey, Big Sur, Catalina, Mojave …) in the theme list – click one to download it, like on Linux.
- A small progress bar with percent when adding a theme or downloading an update – so you always see that something is happening.
- Adding a theme no longer freezes the window.

## 0.1.1

### Windows
- Updates from inside the app: when a new version is out, a "New version – update" link shows at the top; one click downloads it and restarts Dayscape. Checks GitHub at most once a day.
- Report a problem (in Settings): opens a short GitHub form with your Dayscape and Windows versions filled in.

## 0.1.0 – first release

### Windows (new)
- One small `Dayscape.exe` – no installer, no admin rights. Puts itself in your Start menu the first time.
- Sleeps in the taskbar corner (about 8 MB, no CPU) and changes the wallpaper with the sun, with smooth fades.
- Dunes included, WinDynamicDesktop themes (.ddw) can be added, 8 languages, Dynamic / Day / Night from the tray.
- Strip with all of the day's pictures: click to see one, double-click to keep it all day.
- Quit gives your old wallpaper back; Uninstall removes everything.

### Linux
- Wallpapers that follow the sun for your location, with fades of up to an hour.
- GNOME (native time-based wallpaper) and KDE Plasma (helper with stepped fades), lock screen included.
- One theme per screen, pictures made for each screen's exact size; follows newly plugged-in screens.
- Apple's dynamic wallpapers in 6K, downloaded when picked; `.heic`, `.ddw`, own photos, or one photo made dynamic.
- Double-click a theme to use it, double-click a picture to keep it all day, let go of the slider to stop at a moment.
- Top-bar icon: Dynamic / Day / Night, Quit.
- Dark style at night and accent colour from the picture (GNOME).
- Light/dark look, 8 languages, transition length, space used.
- Updates from inside the app, and Report a problem (opens a filled-in GitHub issue).
