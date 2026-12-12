=====================================================================================================
COFFEE GAME LAUNCHER by PBT RESEARCH
A simple, offline setup and start helper for the vodka Xbox translation layer
=====================================================================================================

      ( (
       ) )
    ........
    | Laun |]     "Coffee and Vodka": before you play, Coffee Launcher has vodka compile ("brew")
    \ cher /      every one of the game's shaders. The first time takes long enough to go and
     `----'       make a coffee. After that, the game starts quickly and plays without stutter.
                  Doing this allows systems with low vram to play computationally challenging games.
                  Coffee Launcher also comes with standard high-end PC CRT monitor resolutions.

README CONTENTS: 
  1.  What is Coffee Launcher and what problem does it solve?
  2.  What you need to bring to the party
  3.  Words used in this guide (Context for beginners)
  4.  Setup Step 1 - Getting the vodka translation layer
  5.  Setup Step 2 - Add the parts vodka needs (one time)
  6.  Setup Step 3 - Get Coffee Launcher
  7.  Setup Step 4 - The Coffee Launcher setup helper (first start)
  8.  Setup Step 5 - Check my PC and how to fix what it finds
  9.  Setup Step 6 - Playing a game
  10. The tabs in coffee launcher and what they do
  11. Graphics cards with little video memory (4 to 8 GB)
  12. CRT monitors and custom monitor modes
  13. If something goes wrong
  14. Safety and privacy
  15. Updating vodka
  16. Uninstalling
  17. Building Coffee Launcher yourself
  18. Credits

-----------------------------------------------------------------------------------------------------
1. WHAT IS COFFEE LAUNCHER AND WHAT PROBLEM DOES IT SOLVE?
-----------------------------------------------------------------------------------------------------
vodka (github.com/skuza-oss/vodka) is a free program that runs the Xbox Series version of the game on
a Windows PC. It is made by skuza and contributors. It is not part of this project.

Coffee Launcher is a small window that helps you set up vodka and start it. 
Coffee launcher help with/does the following:
  - walks you through the setup the first time (three steps);
  - checks your PC for the usual causes of crashes and low frame rates, and says in plain English how
    to fix each one ("Check my PC");
  - reads how much video memory your graphics card has and suggests settings that fit it;
  - has vodka compile every shader before the game starts, so the game does not stutter later
    (hence it takes long enough to go make a coffee, but results in a better experience);
  - can switch your monitor to a special mode while you play, and back afterwards (made with CRT
    monitors in mind, but it works for any monitor). Designed for high end sony's (specifically
    the CPD-G520 and rebadged varients). 
  - if the game crashes, tells you in plain English what probably went wrong and what to do.

What Coffee Launcher does NOT do:
  - It does not include the game, and it does not include vodka. You need your own copy of the game.
  - It has no internet code at all. It never downloads, updates or sends anything.
  - It can't make games using mesh shaders (newer way of drawing 3D shapes) run on 10 series cards.

-----------------------------------------------------------------------------------------------------
2. WHAT YOU NEED TO BRING TO THE PARTY
-----------------------------------------------------------------------------------------------------
  [1] Windows 10 or Windows 11, 64-bit.
  [2] An NVIDIA RTX graphics card (RTX 20 series or newer).
        8 GB of video memory is what vodka was tested with.
        6 GB works with lighter settings or CRT uses.
        4 GB may work with the lightest settings, but expect soft textures and some crashes.
        AMD and Intel graphics are not supported by vodka.
  [3] 16 GB of RAM (memory) or more.
  [4] Your own copy of the game: the Xbox Series version that vodka supports. Its folder contains a
      file called game_scarlett_master.exe or something very similar. It's BYOG.
  [5] About 20 GB of free disk space for vodka's shader cache, on top of the space the game takes.
      An SSD makes loading and brewing much faster. Mechanical HDD is not recommended. 
  [6] Microsoft's "Visual C++ Redistributable" (x64). Most PCs already have it. Coffee Launcher
      checks this for you. This can be downloaded from MS is you don't have it already. 

-----------------------------------------------------------------------------------------------------
3. WORDS USED IN THIS GUIDE (CONTEXT FOR BEGINNERS)
-----------------------------------------------------------------------------------------------------
You likely know what these words mean if you got this far and are bothering to read a README. 
However, PBT Research is founded on the belief that low-level learning, clarity, and teaching 
without being condescending are essential for fostering creativity and passion for technology. 

  Video memory (VRAM)   The graphics card's own memory. When it runs out, the game crashes or
                        textures stay blurry.

  Shader                A small program the graphics card runs to draw something. vodka translates
                        the game's shaders for your PC. "Brewing" does all of them before you play.

  Page file             Space on your disk that Windows uses as extra memory when RAM runs out.

  Fingerprint (SHA-256) A long code worked out from a file. If even one byte of the file changes, the
                        code changes. It shows that a download is genuine and undamaged.

  Monitor mode          A size (width x height, in pixels) plus a refresh rate (Hz: pictures per second
                        the monitor shows), for example 1344 x 1008 at 120 Hz.

  Frame rate (fps)      Pictures per second the game makes. "30 fps cap" means it aims for 30.

-----------------------------------------------------------------------------------------------------
4. SETUP STEP 1 - GET VODKA TRANSLATION LAYER
-----------------------------------------------------------------------------------------------------
  1. Go to github.com/skuza-oss/vodka and click "Releases" (on the right side of the page).
  2. From the newest release, download two files: vodka-win64.zip and SHA256SUMS.txt.
  3. Recommended: check that the download is genuine.
       a. Open your Downloads folder.
       b. Click the address bar at the top of the window, type  powershell  and press Enter.
          A blue (or black) window opens.
       c. Type this and press Enter:
              Get-FileHash .\vodka-win64.zip
       d. Open SHA256SUMS.txt with Notepad. Find the line for vodka-win64.zip.
       e. The long code PowerShell printed must be exactly the same as the code in that line.
          If it is not, delete the download and download it again.
  4. Make a folder for vodka, for example C:\Games\vodka
       - Not inside the game's folder.
       - Not inside "Program Files" (Windows does not let programs write files there).
  5. Right-click vodka-win64.zip > "Extract All..." > choose the folder you just made > Extract.


-----------------------------------------------------------------------------------------------------
5. SETUP STEP 2 - ADD THE PARTS VODKA NEEDS (one time)
-----------------------------------------------------------------------------------------------------
vodka needs Microsoft's DirectX 12 runtime files next to vodka.exe, and it looks best with NVIDIA DLSS.
vodka comes with a script that downloads these from their official makers and checks their
fingerprints.

  1. Open your vodka folder (for example C:\Games\vodka).
  2. Click the address bar, type  powershell  and press Enter.
  3. Copy and paste these two lines, pressing Enter after each one:
         Set-ExecutionPolicy -Scope Process Bypass -Force
         .\scripts\get-runtimes.ps1 -Components D3D12,DLSS,FSR
     The first line only lets this one PowerShell window run the script. It changes nothing
     permanently: when you close the window, it is gone.
  4. Wait until it finishes. Your vodka folder now has new folders called D3D12, dlss and fsr.

  Optional extras (add them to the end of the second line, separated by commas):
     SDL3        for game controllers that are not Xbox or PlayStation controllers.
     DLSSRR      NVIDIA's "Ray Reconstruction" (a better ray-tracing denoiser).
     Streamline  needed for NVIDIA DLSS frame generation (RTX 40 and 50 series).

-----------------------------------------------------------------------------------------------------
6. SETUP STEP 3 - GET COFFEE LAUNCHER
-----------------------------------------------------------------------------------------------------
  1. Download CoffeeLauncher.exe from this project's Releases page.
     (Or build it yourself from the source code: see section 17.)
  2. Put it in your vodka folder, next to vodka.exe. Then Coffee finds vodka by itself (LOL).
     (It also works in another folder; you then point it to vodka.exe.)
  3. Double-click CoffeeLauncher.exe.
     Windows may show "Windows protected your PC". That is because the file is not signed by a
     company (signing costs money every year), not because anything is wrong with it. PBT Research
     doesn't actually make "money" so signing is not an option at the moment. Click "More info", 
     then "Run anyway". If you would rather not, build it yourself (section 17): it is
     one source file that anyone can read.

-----------------------------------------------------------------------------------------------------
7. SETUP STEP 4 - THE COFFEE LAUNCHER SETUP HELPER (first start)
-----------------------------------------------------------------------------------------------------
The first time you start Coffee Launcher, a setup helper opens. It has three steps.

  Step 1 - Where is the vodka translation layer?
    Press Browse and pick vodka.exe in your vodka folder. The box below shows whether everything vodka
    needs is there ([ok] = yes, [--] = missing, with what to do).

    "Trust this vodka.exe": tick it if your vodka.exe came from the official vodka release page (or
    you built it yourself). Coffee then remembers the file's fingerprint and refuses to start a
    vodka.exe that has changed since. Nobody can swap it behind your back. When you update vodka on
    purpose, trust the new one (section 15). This is added as a feature to mitigate downloading 
    malware similarly to the SHA-256 Fingerprint. 

  Step 2 - Where are the game files?
    Press Browse and pick the folder of your copy of the game: the one with game_scarlett_master.exe
    (or something similar - BYOG) in it. (Coffee also looks one folder below the one you pick.)

  Step 3 - Check my PC for recommended settings
    Coffee checks your PC and lists what it found (see the next section). Fix the PROBLEM lines first.
    Leave "Use the suggested settings" ticked: it picks settings that fit your graphics card.
    Press Finish. You can open the helper again at any time with "Setup helper..." on the Play tab.

-----------------------------------------------------------------------------------------------------
8. SETUP STEP 5 - CHECK MY PC AND HOW TO FIX WHAT IT FINDS
-----------------------------------------------------------------------------------------------------
The "Check my PC" tab lists everything it looked at. Each line starts with:
  OK        Okay means ok. 
  NOTE      good to know. usually nothing to do.
  WARNING   may cause crashes or slowness. worth fixing.
  PROBLEM   the game will probably not work until this is fixed.(happens if you skip steps too)
Every WARNING and PROBLEM has a "How to fix" line. Nothing on your PC changes unless you press a
button. "Copy report" copies the whole list, which is handy when you ask someone for help.

The most common findings and how to fix them:

  Graphics chip for vodka.exe (laptops)
    Most laptops have two GPUS (small one built into the processor, and the dedicated GPU.)
    Windows may run the game on the small one, which is very slow or crashes. Press
    "Use the NVIDIA card for vodka.exe". This is the same switch as Windows Settings > System >
    Display > Graphics > vodka.exe > High performance, and it needs no administrator rights.

  NVIDIA shader-heap profile
    By default the NVIDIA driver gives vodka only a little memory for shaders, which can make the
    driver reset (the screen goes black for a moment, then the game closes). Go to the Safety tab and
    press "Apply NVIDIA shader-heap profile". Windows asks for administrator approval. If you move
    vodka.exe to another folder later, press it again.

  Page file
    The game needs a big page file. The easiest fix is to let Windows manage it:
    press the Windows key, type  advanced system settings  and open it > under Performance press
    Settings... > Advanced tab > under Virtual memory press Change... > tick "Automatically manage
    paging file size for all drives" > OK > restart Windows. Keep at least 20 GB free on that drive.

  Settings for your video memory
    Go to the Graphics tab and press "Use the suggested settings".

  Power (laptops)
    Plug in the charger. On battery, the graphics card runs much slower.
    On PSU's turn off the eco mode (just for testing purposes). 

  Web browsers (cards with 8 GB or less)
    Close Chrome, Edge, Firefox and so on while you play. They use video memory too.

  Visual C++ runtime
    If it is missing, download "VC_redist.x64.exe" from Microsoft (search for "latest supported
    Visual C++ Redistributable downloads") and install it.

  DirectX 12 runtime / DLSS missing
    Do step 2 (section 5) again. DLSS depends on your GPU so note that and check drivers.

  Monitor mode / Main display
    See section 12.

-----------------------------------------------------------------------------------------------------
9. SETUP STEP 6 - PLAYING A GAME
-----------------------------------------------------------------------------------------------------
  1. On the Play tab, press Play.
  2. The first time, Coffee "brews" first: vodka compiles every shader. This takes a long time once
     (go and make a coffee). The Log tab shows what is happening. Later starts skip this, unless
     vodka, the game or one of the picture effects changed.
  3. The game opens. Useful keys in the game (from vodka):
        F10        vodka's settings menu (including keyboard and controller settings)
        F9         performance overlay (frame rate and so on)
        Alt+Enter  switch between full screen and a window
     For keyboard and mouse, vodka's authors recommend the game's "Classic" control scheme
     (in the game: Pause > Settings > Controls).
  4. When you quit the game, Coffee switches your monitor back (if it switched it).
  To stop the game from outside, press Stop on the Play tab.

-----------------------------------------------------------------------------------------------------
10. THE TABS IN COFFEE LAUNCHER AND WHAT THEY DO
-----------------------------------------------------------------------------------------------------
  Play               Pick the game and vodka folders, brew, play, stop, open the setup helper.
  Check my PC        The check described in section 8.
  Display            Which monitor and monitor mode to use, window mode, frame rate cap, HDR.
                     It also tells you whether the frame rate fits the monitor's refresh rate evenly.
  Graphics           Console preset, video memory limits, upscaler (DLSS / FSR), ray tracing, texture
                     detail, frame generation, Reflex. "Use the suggested settings" is at the top.
  Effects and world  Depth of field, vignette, heat haze, first-person view, draw distance, crowd and
                     traffic density.
  Safety             vodka.exe trust, the mod loader switch, firewall rule, NVIDIA profile.
  Log                Everything vodka prints, plus what Coffee did. "Open logs folder" opens the
                     saved log files.

Every setting has a short hint next to it. "auto" means "let vodka decide".
Coffee saves your choices in CoffeeLauncher.ini next to CoffeeLauncher.exe.

-----------------------------------------------------------------------------------------------------
11. GRAPHICS CARDS WITH LITTLE VIDEO MEMORY (4 TO 8 GB)
-----------------------------------------------------------------------------------------------------
Coffee reads how much video memory your card has and suggests:

  Video memory   Console    Textures         Ray tracing   Upscaler      Frame rate cap
  4 GB           Series S   2 levels down    off           performance   30
  6 GB           Series S   2 levels down    off           quality       30
  8 to 10 GB     Series S   full             on            quality       30
  11 GB or more  Series X   full             on            quality       60

(The 6 GB and 8 to 10 GB lines follow vodka's own advice. The 4 GB line is lighter still.)
It also keeps about 768 MB of the card free for Windows and other programs ("VRAM budget").

More tips for small cards:
  - Close web browsers, Discord, video players and overlays while playing.
  - A smaller game size uses less memory and is faster.
  - Apply the NVIDIA shader-heap profile (section 8).
  - Laptops: plug in the charger, and use the NVIDIA card for vodka.exe (section 8).
  - Keep "Brew first" ticked. Compiling shaders during play causes stutter and uses extra memory.
  - If textures stay blurry or black, lower "Texture detail" on the Graphics tab.

-----------------------------------------------------------------------------------------------------
12. CRT MONITORS AND CUSTOM MONITOR MODES
-----------------------------------------------------------------------------------------------------
When you press Play, it switches the monitor to the mode you picked on the Display
tab. When the game ends, it switches it back. The change is temporary: Windows' own setting stays as
it was.

The mode list
  The modes come from monitor_modes.txt next to CoffeeLauncher.exe (Display tab > "Edit list...").
  One mode per line:     name | width | height | refresh rate (Hz) | note
  For example:           1.3k GTFC | 1344 | 1008 | 120 |
  A refresh rate of 0 means "only set the game's size and leave the monitor as it is".
  The list that comes with Coffee has the usual widescreen sizes, plus example modes for a 21-inch
  CRT (an HP P1130 / Sony CPD-G520). Change them for your own monitor.

Making a mode (Windows has to offer it first)
  Option A, NVIDIA Control Panel:
    1. Right-click the desktop > NVIDIA Control Panel > Display > Change resolution.
    2. Pick your monitor, then press "Customize..." > "Create Custom Resolution...".
    3. Type the width, height and refresh rate. For a CRT, set Timing to "GTF".
    4. Press Test. If the picture looks right, keep it.
  Option B, CRU (Custom Resolution Utility, from monitortests.com): add the mode as a "detailed
    resolution", then run restart64.exe from the CRU folder.
  Stay within the limits in your monitor's manual (for a CRT: its highest horizontal frequency, in
  kHz). A mode the monitor cannot show gives a black screen or "out of range"; Test switches back by
  itself after a few seconds.
  Then press Refresh on Coffee's Display tab. Under the mode it should say "Windows offers this mode".

Make the monitor the main display
  The game opens on the main display. Press Windows key + P and pick "Second screen only", or make
  the monitor the main display in Windows Settings > System > Display.

Smooth motion: frame rate and refresh rate
  Motion is smoothest when the refresh rate divides evenly by the frame rate cap. The Display tab
  tells you when it does. For example:
    120 Hz:  30, 40 or 60 fps are even      100 Hz:  20 fps is even
     60 Hz:  20, 30 or 60 fps are even       85 Hz:  no even cap
  Good start for a CRT and an 8 GB card or less: 1344 x 1008 at 120 Hz with a 30 fps cap.

4:3 and other sizes vodka does not list
  vodka's own size list has only widescreen sizes. For any other size (for example 4:3 CRT modes),
  Coffee turns on vodka's built-in "Ultrawide" mode, which runs the game at the main monitor's own
  size. For that to work:
    - "Switch the monitor to this mode while playing" must be ticked (Display tab);
    - the monitor must be the main display;
    - in vodka's folder, ultrawide\uw-options.ini (made on the first start) must keep
      "auto_res = true" and empty "res_x" and "res_y" lines (Check my PC warns you if not).
  This has not been tested at 4:3 yet. If you use a vodka.exe that was built with the 4:3 sizes
  added, Coffee notices that and passes the size to vodka directly.

-----------------------------------------------------------------------------------------------------
13. IF SOMETHING GOES WRONG
-----------------------------------------------------------------------------------------------------
If vodka stops with an error, Coffee shows a message saying what probably went wrong and what to do.
The same text is in the Log tab, and the full log is saved in the "logs" folder next to
CoffeeLauncher.exe (Log tab > "Open logs folder").

  What you see                                   What to do
  ---------------------------------------------  ------------------------------------------------------
  Error 0xC0000409                               Usually out of video memory or the wrong graphics
                                                 chip: use the NVIDIA card for vodka.exe, use the
                                                 suggested settings, let Windows manage the page file.
  Error 0x887A0005 ("device removed")            The graphics driver reset: apply the NVIDIA
                                                 shader-heap profile, use lighter settings, close
                                                 browsers, plug in the charger.
  "os error 1455"                                Windows ran out of memory: let Windows manage the
                                                 page file and free up disk space.
  Error 0xC0000135                               The Visual C++ runtime is missing (section 8).
  Error 0x80000003                               Game files are missing or damaged: copy the game
                                                 again.
  Brewing crashed                                Press "Brew now" again; it carries on where it
                                                 stopped.
  Black screen or "out of range" on a CRT        The mode is too fast for the monitor: pick a
                                                 slower one.
  Textures stay blurry or black                  Lower "Texture detail" (Graphics tab).
  Stutter                                        Keep "Brew first" ticked, plug in the charger,
                                                 close other programs.

Still stuck? Ask in vodka's community (links in vodka's README). Include the text from "Copy report"
(Check my PC tab) and the newest file from the logs folder. Before posting, look through it: file
paths can contain your Windows user name.

-----------------------------------------------------------------------------------------------------
14. SAFETY AND PRIVACY
-----------------------------------------------------------------------------------------------------
  - No internet code. Coffee never downloads, updates or sends anything.
  - It starts only vodka.exe, with exactly the settings you see. Any vodka settings already set on
    your PC are left out, so nothing hidden is passed along.
  - It refuses to start a vodka.exe whose fingerprint is not the one you trusted (Safety tab).
  - vodka can load "mods" from a mods folder. Mods can do anything on your PC, so Coffee keeps
    vodka's mod loader turned off unless you untick that on the Safety tab.
  - It never asks for administrator rights, except for two buttons on the Safety tab that say so:
      "Block vodka.exe in Windows Firewall"  adds two firewall rules named
                                             "Coffee Launcher - block vodka.exe (out)" and "(in)".
      "Apply NVIDIA shader-heap profile"     runs "vodka.exe nvprofile".
  - It changes a Windows setting only when you press a button that says so. "Use the NVIDIA card for
    vodka.exe" changes one per-user setting (undo it in Windows Settings > System > Display >
    Graphics).
  - "Check my PC" only reads. To see whether the NVIDIA profile is set, it runs "vodka.exe nvprofile"
    without administrator rights.
  - Monitor modes are switched only while you play, and never saved.
  - Logs and settings stay in Coffee's own folder.

-----------------------------------------------------------------------------------------------------
15. UPDATING VODKA
-----------------------------------------------------------------------------------------------------
  1. Download the new vodka-win64.zip (and check it, as in step 1).
  2. Extract it over your vodka folder, or into a new folder.
  3. Do step 2 (section 5) again if the new release asks for it.
  4. In Coffee: Safety tab > "Trust the current vodka.exe" (the fingerprint changed, so Coffee
     refuses the new file until you trust it).
  5. If you used a new folder: Play tab > vodka.exe > Browse; Safety tab > apply the NVIDIA
     shader-heap profile again; Check my PC > "Use the NVIDIA card for vodka.exe" again.
  The first start after an update brews again.

-----------------------------------------------------------------------------------------------------
16. UNINSTALLING
-----------------------------------------------------------------------------------------------------
  - Delete CoffeeLauncher.exe, CoffeeLauncher.ini, monitor_modes.txt and the logs folder.
  - Optional:
      vodka's shader cache: delete the folder %LOCALAPPDATA%\larp (paste that into the Explorer
        address bar), or the cache folder you picked on the Play tab.
      Firewall rules: Windows Security > Firewall & network protection > Advanced settings >
        Outbound Rules and Inbound Rules > delete "Coffee Launcher - block vodka.exe".
      Graphics chip setting: Windows Settings > System > Display > Graphics > vodka.exe > Remove.

-----------------------------------------------------------------------------------------------------
17. BUILDING COFFEE LAUNCHER YOURSELF
-----------------------------------------------------------------------------------------------------
Coffee Launcher is one C# file: src\CoffeeLauncher.cs. You can read all of it.
  1. Download this project (green "Code" button > "Download ZIP") and extract it.
  2. Double-click build.cmd.
  It uses the C# compiler that comes with Windows (or Visual Studio 2022, if you have it). It
  downloads nothing. When it is done, it prints the new CoffeeLauncher.exe's fingerprint.

-----------------------------------------------------------------------------------------------------
18. CREDITS
-----------------------------------------------------------------------------------------------------
  - vodka: skuza and contributors, GPL-3.0-or-later (github.com/skuza-oss/vodka). vodka builds on the
    work of many others (VIctory, larp, VI-Ultrawide and more); see vodka's README.
  - "Check my PC" and the crash explanations follow the checks in vodka's own launcher.
  - Coffee Launcher is an independent project. It is not made by, or connected to, vodka's authors
    or the game's makers.
  - Coffee Launcher is developed by BPT Research in Pittsburgh, PA with the assistance of AI coding
  - tools. This README is written by a real human.
