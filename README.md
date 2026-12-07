> **About this repository:** this is a public copy of our team's private repository, kept up to date with it.
> It has the same code and the same commit history (every commit, author and date), with a few differences:
>
> - **Third-party assets are left out.** Models, textures, sounds and animations from the Unity Asset Store,
>   Mixamo, Sketchfab and similar sites are licensed for use in the game, but not for sharing as raw files,
>   so they're removed from every commit. Opening the project in Unity shows some objects as missing or pink.
>   Everything the team made is included.
> - **Pull requests and issues are in the [wiki](../../wiki).** GitHub can't copy them between repositories,
>   so they're archived there with their descriptions, reviews and comments. Numbers like #309 in commit
>   messages refer to those pages.
> - **Releases were re-published**, so their dates on GitHub are later than the originals. The real date is
>   noted in each release. To play the game, download the latest build from [Releases](../../releases).
> - The commit that adds this note exists only in this copy.

# Donka-Phi-Pisa

The game is a 2-4 player co-op horror-adventure game for PC centered around a group of pledge brothers rushing a fictional fraternity at a fictional university. As part of their pledging process, the players are dropped off in a remote forest and tasked with finding their way back to civilization. What begins as a seemingly harmless fraternity challenge quickly takes a dark turn when the group discovers that the forest is haunted. Players must work together, survive supernatural threats, and find a way to escape.

## Credits

- **Flashlight model**: "[Horror game] Flashlight [Download Game-ready]" by Oskar "K1TT3N" Adamczyk ([Sketchfab](https://sketchfab.com/3d-models/horror-game-flashlight-download-game-ready-a8def4fb92ee4b3383726d053ff0f0e1)), licensed under [CC BY 4.0](http://creativecommons.org/licenses/by/4.0/). Scaled and rotated for use as the player's held flashlight.
- **Donkey model**: "Donkey" by [Quaternius](https://quaternius.com) ([Poly Pizza](https://poly.pizza/m/qmX6nhnvp7)), public domain (CC0). Used for the ridable donkeys.

## Download Instructions

**Windows Installation and Run Instructions**

1. Please visit our GitHub repo on the [releases](https://github.com/paoloprogram12/Donka-Phi-Pisa/releases) page.
2. See the latest release, and find the **Assets** section. Click **Friendslop-Windows.zip** to start the download.
3. Go to your **downloads** folder, **right-click** on the **zip** file, and **extract** the zip to your desired folder. *Note: do not run the game from inside the zip; it must be extracted.*
4. Within the extracted folder, double-click the ‘**CS 180 Friendslop.exe**’ file to load the game.
5. ⚠️ If a blue ‘**Windows protected your PC**’ box appears, **click** ‘**More info**’ and then **click** ‘**Run anyway**.’ *Note: This appears because the game is not signed by a registered publisher.*
6. If a **Windows Defender Firewall** box appears, check **both Private** and **Public networks** and click **Allow access.** This is necessary for multiplayer to work.


**macOS Installation and Run Instructions**

1. Please visit our GitHub repo on the [releases](https://github.com/paoloprogram12/Donka-Phi-Pisa/releases) page.
2. See the latest release, and find the **Assets** section. Click **Friendslop-Mac.zip** to start the download.
3. Go to your **downloads** folder, and **double-click** the zip file to unzip it. You will get a **CS 180 Friendslop.app** file.
4. Prior to opening the app, you **must** remove the macOS download block. Since our app isn’t signed with an Apple developer certificate, without this step, macOS will say it is **damaged** or **can’t be opened.**<br>
   &emsp;a) Open **Terminal** (Cmd + Space, type Terminal, press **Enter)**.<br>
   &emsp;b) Type **xattr -cr** with a space after it. **Don’t press Enter yet**.<br>
   &emsp;c) Drag **CS 180 Friendslop.app** from **Finder** onto the **Terminal** window. Its path should fill after the command.<br>
   &emsp;d) Press **Enter.** If it works, nothing is printed in the Terminal.<br>
5. Double-click **CS 180 Friendslop.app** to start the game.<br>
   &emsp;a) If the app still won’t open, run one more command in **Terminal**: type chmod -R +x (with a space after it), drag **CS 180 Friendslop.app** onto the **Terminal** window, press **Enter,** and try opening the game again.<br>
   &emsp;b) If macOS still blocks the game, open **System Settings -> Privacy & Security**, scroll down to the message about “CS 180 Friendslop”, and click **Open Anyway** and confirm.<br>
6. When asked, click **Allow** for **incoming network connections** (needed for multiplayer) and **microphone** access (needed for voice chat).
7. If a popup says **CS 180 Friendslop** wants to use your confidential information stored in “**com.epicgames.sdk.connect.access_token**” in your keychain, enter your **Mac login password** and click **Always Allow**. *Note: This is used by Epic Online Services for online multiplayer. No Epic account is needed.*

**Loading the Game**

After a short game booting intro, the title screen appears. **If you’d like,** sit on the title screen for roughly 70 seconds and sit on the main menu screen without selecting anything. You will **observe** a short animation and will enjoy a surprise.

**Hosting a Game**

1. Click **Play**. Click **Host Online** to play with people anywhere, or **Host on Wi-Fi** to play with friends on the same network.
2. Pick a mode:<br>
   &emsp;**a. Tutorial:** starts in the frat house<br>
   &emsp;**b. Forest:** the full game<br>
   &emsp;**c. Demo:** a shorter run through both forest maps<br>
3. Enter your username, and confirm.
4. You are now in the **LOBBY** screen. You will see those who have joined your lobby and their usernames, and can also use voice chat to communicate with them.
5. When everyone is in, everybody must click **Ready Up**. Once all players are ready, a countdown starts and the game loads. 

**Join a Game**

- **Browse Lobbies:** lists online games and games on the same Wi-Fi. Click a lobby, enter your name, and click **Ready Up.**
- **Join by IP:** type the host’s IP address and click **Join.** This only works if you’re on the same network.
- The game supports **2-4** players and one player can ready up alone and try it solo. Online play uses Epic Online Services and does **not** require an Epic account.

**Game Controls**

All keys except number keys and **Esc** can be changed in **Settings->Key Bindings**. While playing, press **Esc** and click **?** to see this list in game.

**On Foot**

| Key | Action |
|---|---|
| **W A S D** | Move |
| **Mouse** | Look Around |
| **Left Shift** | Sprint (uses stamina) |
| **C** | Crouch |
| **Space** | Jump/pull pants up |
| **E** | Interact/pick up/charge |
| **G** | Drop item/paddle |
| **1-4 or Scroll Wheel** | Select hotbar item |
| **F** | Flashlight/hold to drink/throw |
| **R** | Swap in a battery |
| **Tab** (hold) | Pledge card, objectives, and player list |
| **M** | Map (forest levels) |
| **B** (hold) | Emote wheel (move mouse to choose, click) |
| **V** | Push to talk (if on in **Settings**) |
| **T** | Text chat, only after you die (**Enter** to send) |
| **Esc** | Pause menu |

**Items**

| Key | Action |
|---|---|
| **Left Click** (holding pledge rope) | Tie the rope to a teammate, object, or surface |
| **Left Click** (hold, looking at your rope) | Haul the rope in |
| **E** (hold, while tied) | Untie |
| **Left Click** or **F** (holding firework launcher) | Fire |
| **Right Click** (hold, holding firework launcher) | Aim down the sight |

**Riding a Donkey**

| Key | Action |
|---|---|
| **E** | Get on/get off |
| **W** | Ride where you look |
| **A/D** | Turn |
| **Left Shift** | Gallop |

**Minigames**

| Key | Action |
|---|---|
| **Space** | Push-ups: press when the marker is in the zone |
| **Space** (hold) | Chug: hold to drink |
| **1/2/3** | Rock, paper, scissors |

**After Dying (Spectating)**

| Key | Action |
|---|---|
| **Left Click, ->, or D** | Watch next player |
| **Right Click, <-, or A** | Watch previous player |
| **Mouse** | Tilt the view |
