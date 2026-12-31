# Developing PotaTube

How the program works inside and what to watch out for. The structure of the folders, the updates and the building are in [README.md](../README.md).

## Rules

- The program, file names, comments and logs are in English only. Other languages are only in `files\languages.txt`, complete for all 20 languages.
- Windows only, no administrator rights, no changes of drivers or security settings. The installer is for the current user: Program Files would break the automatic updates.
- Helper programs only from official sources (mpv.io links, GitHub releases of yt-dlp and deno, Microsoft.Web.WebView2 from NuGet in `lib\webview2`), in `programs\` (outside Git), each with its LICENSE file.
- Versions: users see two numbers (0.13), the second rises with every release. Inside there are three with the third always 0 (`Paths.Shown` makes the shown form).
- Shapes have rounded corners: 12 for cards, their pictures and buttons, 10 for smaller boxes, half the height for bars and sliders. One accent color (`Theme.Accents`), otherwise white, black and gray.
- The logo is a flat potato in brick (`#B5432B`, also the default accent color) with a white triangle. The same shape is in `MainWindow.xaml`, `Launcher.cs`, `Setup.cs`, `Benchmark.cs` and `tools\make-icon.ps1` (the icon): change all of them.
- Build: `.\build.ps1 -Release .\release -Tools .\programs`.

## Good to know

- C# 5 only: the compiler that is part of Windows (`csc.exe`) is used, nothing is installed. No `$""`, `?.` or `nameof`.
- A strict firewall may block the first connection of each new program until it is allowed.
  For tests on such a computer set the environment variable `POTATUBE_FIREWALL_WAIT=15` (seconds, user variable is enough): the update check of the launcher, yt-dlp -U and audience detection are then tried again after that time.
  Without it nothing waits, so users get results fast.
  Such a firewall remembers programs by their file, so every new build would be asked about again.
  Therefore test builds (`-Test`) connect only through `curl.exe` of Windows (`src\app\TestNet.cs`, `Curl` in `Updates.cs`); release builds use .NET as before.
  Keep any new network access in the app or launcher behind the same `#if TEST` switch. Tests build in `%TEMP%\potatube-test\`.
  `tools\check-tools.ps1` says when the installed PotaTube got a new yt-dlp, mpv or deno (yt-dlp updates itself, so a firewall may ask again) and when a newer official release is out for `programs\`.
- The installer `PotaTube-setup.exe` (`src\setup\Setup.cs`, under 200 KB) downloads what it installs: the newest version as the parts of the release `updates` (update.json, sha256 checked),
  an older one as the portable zip of its release (versions from `FirstVersion` on; only those with the first number of the newest, so after 1.0 no 0.x, unless `--all-versions`). Over an installation it keeps the tools it has in the same or a newer version, so an update is quick.
  It is the same file for many versions: `about.txt` inside it holds the repository and the hash of its sources and texts, and `publish-release.ps1` uploads the previous release's file again while that hash is the same, so browsers and SmartScreen learn to trust it.
  Only the texts it uses go into it (`T("...")` in Setup.cs; keys it builds in code are listed in `build.ps1`). The installed `uninstall.exe` is the same file, by its name it removes.
  An older version chosen in it writes `data\updates\hold.txt`: the launcher then does not download the application (the tools still), only the button in the settings finds the newest and asks (`OfferNewest`); the newest version installed removes the hold.
  Until the versions and the choices are downloaded the window shows only a moving bar ("Finding the newest version"), so the choices never change under the user's hands; without a connection the same screen says it waits for one and tries every 5 s, then fills itself once (downloads time out after 20 s, so a router that is down does not leave it waiting for minutes).
  Its choices are select boxes (the list floats over the window, which never grows) and check boxes. What it offers and in which order comes from `src\setup\choices.json`:
  built-in ones (language, autostart, version, desktop, menu; one left out comes at the end) and settings of the application (`select` with options and hints, `check` true/false),
  labels as keys of `languages.txt`. The build turns it into `setup-choices.json` with all languages, published in the release `updates`, so a new choice needs no new installer
  (an older installer skips types it does not know). An installed application keeps its values; silently `--set=kids:2`. Now: who is watching (`kids`);
  another mode than Unrestricted opens Settings > Limits (the mode, the parental lock) at the very first start of the application, once (`limitsShown`, test mode `firststart`).
  `tools\test-setup.ps1` (hidden, about a minute) builds a test release 1.1 with an older 1.0 and 0.25 and installs from it on the disk (`POTATUBE_SETUP_SOURCE` = file:///…): pictures of the window and the lists, silent installations with each start with Windows choice, `--set` of a choice,
  an installation over an installed one, the hold, the removal (exit code = errors).
- XAML is loaded at run time, so a mistake in it appears only after the start.
- Icons are signs of the font Segoe MDL2 Assets. Older Windows 10 has fewer of them (an empty box instead, ED1A was one) and a newer Windows does not show it: prefer signs the program already uses or codes up to E8FF, otherwise draw it.
- One test mode in its own folder, hidden, with results and pictures: `tools\test-mode.ps1 -Mode <mode>`, the modes are listed at the top of the script (update check button, restarts for updates, old update status, settings dark and light, empty catalog).
- The controls of the player (`files\player.lua`) can be seen without a window: `tools\render-player.ps1 -Out picture.jpg [-Volume 0] [-Keys 'DOWN']`.
  Use it after changing their look; mpv windows started for tests take the keyboard.
  The screen shown when the clicked video does not load (the reason from yt-dlp's error, `why_of` in `player.lua`): `-Failed bot -Language cs`.
  The screen while the next video of the queue loads: `-Next 'title|channel;title|channel;title|channel' -Language cs` (its pictures, `overlay-add` from `QueueForPlayer` in `MainWindow.cs`, are gray rectangles there).
  Several states in one picture: `tools\side-by-side.ps1 -Out compare.png -Crop x,y,w,h -Zoom 3 a.jpg b.jpg …`.
- The mouse and the volume in the player: `tools\test-player.ps1` (a few seconds, no window, a made-up mouse and clock; exit code = errors).
- The slow test computer has a Pentium 987 (2 cores) and Intel HD graphics: hardware decoding of H.264 only, up to 1080p, no usable OpenGL. 720p and 30 fps is chosen there.
- Automatic playback values come from the driver of the graphics card (`Hardware.cs`). When more than 10 % of frames of a video watched for a minute are dropped
  (`FRAMES` lines of `player.lua`), `CheckStutter` in `MainWindow.cs` lowers them one step and remembers it in `settings.json` (`autoMaxFps`, `autoMaxResolution`).
  Test without a video: test mode `stutter`.
  The decoder mpv used is in the `FRAMES` lines too: when DXVA2 had to copy the frames back (`dxva2-copy`, the card cannot do it directly), the settings call it "DXVA2 copy" on that card (`dxva2Seen`, `Hardware.Dxva2Name`).
- Test of this computer (`Benchmark.cs`): the third button at the end of the installer (`--benchmark`, no window before, then Open or Close) and the button under the playback values in the settings.
  mpv plays one of `Benchmark.Videos` (the first; the next ones only when it does not load or lacks the resolution) through its IPC pipe, 12 s per step after a stock of 15 s,
  from 480p at 30 fps up to the largest screen (`Hardware.LargestScreen`) and 60 fps there. It starts at the driver's estimate, goes up while smooth (< 3 % dropped and the player under 80 % of the processor), down while not, and tries the processor when the card fails.
  The user sees only our own dark screen (logo, title, step, progress) drawn over the video, which is still drawn at full size below it, so the card does the work of real playback; the test mode saves it as `benchmark-screen.png`.
  On battery it first asks to connect the charger (Windows slows the computer down); a test run on battery says so in reports.
  The speed makes each step decode exactly its frames per second (a 24 fps film at 1.25 for 30 fps). The result (`bench*` in `settings.json`) replaces the driver's estimate while the graphics card is the same;
  another card asks for a new test at the start. Reports say when and from where it ran. Test: test mode `benchmark` (with `POTATUBE_MPV='--fs=no --geometry=640x360+20+20 --focus-on=never --ontop=no'` it stays small and leaves the keyboard alone; `POTATUBE_ONLY_DXVA2=1` starts it low).
- YouTube marks only a part of the videos as made for kids (about 28 % in a Czech sample). Detection is in `Audience` in `Settings.cs`; it reads an undocumented YouTube answer and can break. Then only words in titles decide.
- Young searches in YouTube's restricted mode (`SafeSearch.cs`, `youtubei/v1/search` with `enableSafetyMode`): one query gives about 20 videos, all allowed (audience `allowed`), so they are not asked about one by one
  (a refresh: 17 queries instead of about 150). Every 6 hours it first confirms with a blocked video (`blockedSamples`) that YouTube still respects the restriction; when not, yt-dlp and a query for each video as before.
  `allowed` says nothing about "made for kids": in the Kids mode it counts as unknown (`Audience.Unknown`). Channels and playlists, and the Kids mode, still ask about each video. Test: test mode `safesearch`.
- YouTube must be asked little: too many queries from one address and it wants a sign-in for every video ("not a bot"), on the whole internet connection.
  Refresh every 12 hours (`Refresher.RefreshHours`), a full catalog gets only a random part of the topics with pauses, audience queries are limited per refresh, known audiences are not asked again.
  After a robot check or HTTP 429 `YouTubePause` (`data\youtube-pause.txt`) stops the background for 6 hours; a video played without the sign-in ends it. In the pause a signed-in user plays with the sign-in at once (`player-signin-first`).
  The player stops the queue at the robot check. Do not run the test modes that ask YouTube (`search`, `kidssearch`, `safesearch`, `empty`, readme-shots) again and again; `stutter` with `-Data` (a catalog) tests the pause offline.
- The catalog must be saved continuously: the first version saved it only after the refresh (about 2 minutes) and lost everything when closed earlier.
- `data\` is never touched by updates.
- Modes by age (`kids` in `settings.json`): 2 = Kids (only videos YouTube marks for kids, and full-length fairy tales: `fairy-tales` topics of the language, `general` audience, 45 min+, `fairy-words` in the title, no `young-block` words), 1 = Young (what YouTube's restricted mode allows, without `little-words` and `young-block` words, own topics `search-young` of the language and of English, videos in other languages are kept, those in the chosen language come first), 3 = Senior (everything, own topics `search-senior`, search on, no parental lock offered), 0 = Unrestricted (the default, no badge in the header).
  Songs: topics `songs-kids` and `songs-young` (Young also the English ones), at least one in each refresh. The restricted mode does not care about lyrics, it allows even videos named "Explicit",
  so in Young each song is looked up in YouTube Music (`Songs.cs`, one query for a video), which marks explicit songs. `audience` is then `song` or `explicit`; `unchecked` waits for the next refresh and is not offered.
  What looks like a song (`song-words`) and is not found there, and long mixes, are not offered; "Artist - Song" without such words is refused only when it is found with the mark. The mark comes from the publishers, so it is not perfect.
  Test: test mode `songs`; with `POTATUBE_QUERIES=topics` the song topics of every language.
  Searches teach the catalog (`Interests.cs`, `interests<mode>.json`): frequent, recent and similar searches add queries to the refresh and raise matching videos.
  One channel does not fill the page: each further video of a channel loses a step of its score in `Picker.Order` (big after two watched videos of the channel, small after ten).
  How the Home page (`new` in the code) would be ordered for a given catalog and history: `tools\test-mode.ps1 -Mode feedback -Data <folder with catalog-<lang>.json and history.json>`, the report lists the first 60.
  Each mode has its own catalog and favorites. When the audience detection breaks, words decide and Young becomes stricter, not looser.
  How the videos of a search would be sorted into the modes (for tuning topics): `tools\probe-topic.ps1 -Query "..."`.
  `tools\check-youtube.ps1` checks the detection, the yt-dlp search, that YouTube still offers H.264 at 720p+ for old graphics cards and that a video of the test of this computer plays, in the order of `Benchmark.Videos` (exit code = errors).
- Search (`Search.cs`): a box at the top of the Home page (no page of its own), the results replace the offer of Home until Back (it takes the place of the search button when the box is emptied; Home in the menu and Esc do the same). Always in Unrestricted and Senior, in Young only with `youngSearch`, in Kids only with `kidsSearch` (a parent turns them on). Results are checked by `Audience.Suitable` like the catalog.
  Earlier searches (buttons) are shown only after a click into the box, floating over the videos: others should not see what was searched, and the videos must not move under the mouse.
  Suggestions while writing come only from earlier searches of the same mode (`search-log.json`, `interests<mode>.json`), never with own blocked words, in Kids and Young never with `young-block` words.
- Menu pages are named as on YouTube in each language (Home, History): users come from YouTube. History (`history`) has everything played, the last first: unfinished videos the red bar and they continue there, finished ones a check mark.
- Overview for parents (`Overview.cs`), tabs: history (with where the last play ended), searches (`search-log.json`, all modes; deleting one also removes its button and what its mode learned), hidden (`hidden.json`; each can be offered again),
  blocked words (`blocked-words.json`: `own` words block in every mode, checked first in `Audience.Suitable`; `off` turns off single alternatives of the built-in `young-block` lists, `Picker.ReadBlockedWords`).
  Test: `tools\test-mode.ps1 -Mode search -Settings '{"language":"cs"}'` (the box, suggestions, clearing, Back, the tabs; window-overview-*.png).
  The parental lock (`ParentalLock.cs`) keeps a salted hash of the PIN in `data\parental-lock.txt`; deleting that file removes the lock.

## YouTube sign-in

- Optional, page YouTube account in the left menu (`SignIn.cs`). The user signs in to Google in a window of Microsoft Edge WebView2 (the libraries in `lib\webview2`, copied by the build;
  the runtime is part of Windows, when missing the app installs it in the background a few minutes after the start with Microsoft's bootstrapper, without administrator rights).
  Only one installation runs at a time: a user who wants to sign in meanwhile waits for it.
  WebView2 does not need Edge and never falls back to Internet Explorer.
- Its YouTube cookies go to `data\youtube-signin.txt` (cookie file of yt-dlp), the name of the account to `data\youtube-account.txt`, the window's profile to `data\cache\webview`.
  They never go into reports (`Feedback.cs` says only yes or no). Signing out deletes all three.
- The window opens the address of YouTube's own button Sign in, which ends on `youtube.com/signin`: only there YouTube certainly gives `LOGIN_INFO`, the cookie that makes a sign-in.
  The window looks for it every second, so closing it early does no harm; signed in to Google without it, it asks YouTube once more and notes it in `hardware.log`.
- `player.lua` uses `cookies=` (one more try) only when YouTube wants a signed-in user, or from the start in the hours after it did (robot check, a sign-in it no longer accepts, a video for adults when `signInAdult` and not Kids or Young).
  When that is the clicked video and it still fails, the player closes at once and the window explains it and offers the sign-in (`AskSignIn`).
- A saved sign-in YouTube no longer accepts is first renewed without the user (`RenewSignIn`, `SignIn.Renew`): the window opens off the screen, forgets its YouTube cookies and goes through Google's sign-in page.
  While Google still knows the window, it goes on to YouTube by itself, the new cookies are saved and the video starts again. When Google waits for the user (a password, a confirmation), the user is asked as before;
  the data of the window stay, so Google can offer the account it knows. At most once an hour. When YouTube refuses even the renewed sign-in, all data are deleted for a completely new one. The password is never saved.
- Test: `tools\test-mode.ps1 -Mode signin` with `POTATUBE_WEBVIEW_PROFILE` = a WebView2 profile already signed in to Google (it signs in by itself, finds the name).
  The renewal: `-Mode signinrenew`, with made-up answers instead of Google and YouTube, so without the internet.

## Reports from users

- Settings > Program > Report a problem (`Feedback.cs`): the message, the computer (dxdiag, Windows, memory, screens), `playback.log` (each video: watched, end reason, dropped frames; the player's exit code), extracts of `mpv.log` and `mpv-previous.log`, the other logs and the first 60 videos each mode offers. User and computer names are replaced.
  Kept small (about 20 KB): only the system and display parts of dxdiag, no debug lines of mpv, long lines cut.
- A report is in English, only the message (and the names of videos and channels, and searches) is in the user's language. So the program runs with English messages of .NET (`Language.EnglishMessages`),
  errors go into the logs through `Files.Why`, which writes errors of Windows as numbers, and `English` in `Feedback.cs` leaves out the program's texts given to the player.
- It is posted to a small server (`FeedbackUrl`, rate limited) and is not public. Test without sending: test mode `feedback`; with `POTATUBE_FEEDBACK_URL` set it sends too.
- When it cannot be sent, the report is saved on the user's desktop.
