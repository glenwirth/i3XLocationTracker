# i3X Location Tracker

A browser app (ASP.NET Core, .NET 8, Windows) that connects to an [i3X](https://github.com/cesmii/i3X) server, discovers every object whose type is `Location`, and plots their live X/Y trajectory in real time. There's no polling: it's driven entirely by the i3X push-subscription (SSE) API. It can also send commands to any object.

Built for tracking things like AMRs (autonomous mobile robots) that report `{ Timestamp, X, Y, Z, Battery, IsMoving, Product }` readings.

Built with Claude Code; the [i3x-mcp](https://www.npmjs.com/package/i3x-mcp) MCP server was used during development for Claude to explore the live i3X server's object catalog and capabilities.

See [Chat-Transcript.pdf](Chat-Transcript.pdf) for the full conversation this app was designed and built in. It started as a Windows desktop (WPF) app, which was later replaced by this browser version.

**Watch the video:** [Lego Spike Prime AMR tracking using i3X Location Tracker](https://youtu.be/q1DXeadbYBo)

[![Video: Lego Spike Prime AMR tracking using i3X Location Tracker](https://img.youtube.com/vi/q1DXeadbYBo/maxresdefault.jpg)](https://youtu.be/q1DXeadbYBo)

---

## Using the app

1. **i3X Connection**: the Base URL defaults to `http://localhost:8885` and the username to `administrator`; change them if yours differ. Enter your Intelligence Hub password and click **Connect**.
2. **Location Objects**: adjust the type filter if needed (default `type:Location`), then click **Discover**.
3. Click **Start Tracking** to open the subscription and begin streaming. The table and trajectory chart update live.
4. Uncheck an object's box in the first column to hide its line on the chart without stopping its data. The box in the column header shows or hides all of them at once.
5. Click **Stop Tracking** to end the subscription cleanly.
6. To command an object, pick it in the **Write Command** panel (or click its row), choose Command and Color, and click **Send**.

Settings are remembered automatically, so there's nothing to save manually.

---

## Features

### Connection
- Connects to an i3X server over its versioned REST API. You only enter the server's Base URL (default `http://localhost:8885`; `http://` is assumed if left off); the app adds `/data/v1/login` to log in and `/i3x/v1` for i3X.
- Logs in with an Intelligence Hub username (default `administrator`) and password through `POST /data/v1/login` and uses the returned `access_token` as the bearer token for every i3X call. Leave the password blank if the user has none, or for a server that needs no login.
- When the access token expires or is refused, the app logs in again by itself, including while tracking.
- `Connect` checks the login, then validates the server via `GET /info` and reports its name and spec version.

### Discovery
- `Discover` calls `GET /objects` filtered by a configurable **type filter** (default `type:Location`) to find every matching object.
- Falls back to an unfiltered `GET /objects` + filtering in the app if the server doesn't support the query-param filter.
- Each discovered object gets its own color, used consistently in the chart line, its marker and the legend.

### Live tracking: streaming, not polling
`Start Tracking` opens a real i3X **subscription** and streams updates as they happen:
1. `POST /subscriptions` opens a subscription under a generated client ID.
2. `POST /subscriptions/register` registers every discovered element against it.
3. `POST /subscriptions/stream` opens the i3X Server-Sent-Events stream. The server reads it continuously and passes each update on to the page, also as Server-Sent Events. Nothing re-fetches values on a timer.
4. If the stream drops or the i3X server closes it, the app reconnects after a 3-second delay.
5. `Stop Tracking`, or closing the page, ends the stream and calls `POST /subscriptions/delete` to clean up on the i3X server.

### Trajectory chart
- A single X/Y plot, **X on the horizontal axis, Y on the vertical axis**, showing each tracked object's path as a line with small dots along the trail. It keeps a 10-minute rolling window and trims older points automatically.
- A **star marker** shows each object's current position, labelled with its name when four or fewer objects are shown.
- Hover over the chart (or tap it on a phone) to see the nearest point's object, X, Y and time.
- The checkboxes in the table's first column show or hide an object's line without dropping its subscription. The header checkbox selects all or none, and shows a dash when only some are selected.
- **Clear History** erases the trails without stopping tracking. Each object keeps its current-position star, and new trails start from there.
- Axes autoscale to the live data range. The chart is drawn on a canvas with no outside libraries, using a color palette checked for colorblind separation and contrast on the dark background.

### Live data table
Shows, per discovered object: name, element ID, latest X/Y, product, battery, moving flag, last-update time, and a status column (`live`, `waiting for data…`, `no X/Y data`) for at-a-glance health.

### Write commands
The **Write Command** panel sends a JSON payload to any object, addressed by its Element Id, with `PUT /objects/value`:
- **Object** lists every object on the server (any type, loaded on Connect; ↻ reloads it). Clicking a row in the table, or typing an **Element Id** directly, also sets the target.
- **Command** (`GO` / `STOP`) and **Color** (`NONE` / `BLUE` / `RED`) generate the payload, e.g. `{"Command":"GO","Color":"BLUE"}`. The **Payload** box is editable, so any valid JSON can be sent.
- **Send** writes the payload as the object's new current value (quality `Good`, current timestamp) and shows success or the server's error under the panel.
- The target Element Id, command and color are remembered with the other settings.

### Fits your screen
- Click the title of **i3X Connection**, **Location Objects**, **Write Command** or **Live Data** to collapse or expand it. **Live Data** keeps showing the connection status, such as "Streaming live…", when it's collapsed.
- The page opens with **i3X Connection** and **Location Objects** expanded and the other two collapsed. **i3X Connection** collapses by itself once you connect, and stays open if connecting fails.
- The page is sized to the window, so the trajectory chart stays on screen and grows when you collapse a group. In a short window the table shrinks first and scrolls.

### Works on phones
On a phone or narrow window the page rearranges itself: fields stack full-width with larger tap targets, and the table keeps the checkboxes, Name, X, Y, Product, Battery and Status, hiding Element Id, Moving and Last Update. The chart fills the width, and fits on the screen with the top three groups collapsed; tap a point to see its details and tap empty space to hide them.

### Settings and password
The connection fields (Base URL, username and type filter) and the Write Command choices are saved automatically, and the password when you click **Connect**, to:
```
%AppData%\I3XLocationTracker\settings.json
```
- Saves are **debounced** (400ms) so a burst of keystrokes becomes one save, and are written atomically (write-to-temp then replace) so a crash mid-save can't corrupt the file.
- **The password is never written in plain text.** On Windows it's encrypted with DPAPI for the account the server runs under, so only that account on that machine can read it. On Linux and in Docker it's encrypted with a key kept beside the settings, so anyone who can read that folder or volume can decrypt it.
- **The password is never sent back to the page.** The page can replace it, but can never read it back. Changing the Base URL to a different server clears it, so it's never sent to a server you didn't enter it for.
- **The access token is kept in memory only**, on the server.

---

## Requirements

- Docker (Git is optional). It also provides the i3X server, HighByte Intelligence Hub.
- Without Docker: Windows with the .NET 8 SDK, and an i3X server reachable over HTTP(S), such as HighByte Intelligence Hub. See the [appendix](#appendix-installing-on-windows-without-docker).

## Run it

> ### 🐳 Use Docker: one command installs everything
>
> You get this app, HighByte Intelligence Hub and the demo project with simulated AMRs, already set up to work together. There's nothing else to install or configure.

1. Install [Docker Desktop](https://www.docker.com/products/docker-desktop/), or Docker Engine with the Compose plugin on Linux, and start it.
2. Get this repo, either way:
   - **Without Git:** download the [ZIP file](https://github.com/glenwirth/i3XLocationTracker/archive/refs/heads/main.zip) and extract it.
   - **With [Git](https://git-scm.com/downloads) installed:** run `git clone https://github.com/glenwirth/i3XLocationTracker.git`.
3. Open a terminal in the folder that contains `compose.yaml`, and start the containers:

   ```bash
   docker compose up -d --build
   ```

   This accepts the [HighByte license agreement](https://www.highbyte.com/hubfs/highbyte_intelligence_hub_eula.pdf). Without a license file, the hub runs as a 2-hour trial each time it starts.

4. Give Intelligence Hub about a minute to start, then open <http://localhost:5085>.
5. Click **Connect**, **Discover**, then **Start Tracking**. The connection fields are already right for the demo.

From another computer or a phone on the same network, open `http://<this-computer's-IP>:5085`. The firewall must allow inbound TCP port 5085.

> **This is a test program.** It is open to the whole network over plain HTTP with no login. Anyone who can reach port 5085 can change the connection settings and use **Write Command to move physical robots**, so only run it on a network you trust.

**Already have an Intelligence Hub?** Run only the app with `docker compose up -d --build i3x-location-tracker`, and see [Demo i3X server config](#demo-i3x-server-config) for the hub settings it needs.

**Can't use Docker?** See [Installing on Windows without Docker](#appendix-installing-on-windows-without-docker).

### Change the ports

If a port is already taken, change it in the [`.env`](.env) file in the repo folder, such as `PORT=5086`, and run `docker compose up -d` again. Keep the file: it also names the deployment settings file the hub needs.

| Variable | Default | Port for |
|---|---|---|
| `PORT` | 5085 | This app's page |
| `HIGHBYTE_CONFIG_PORT` | 45245 | Intelligence Hub's configuration page |
| `HIGHBYTE_DATA_PORT` | 8885 | i3X and the login; the app's default Base URL follows it |
| `HIGHBYTE_MQTT_PORT` | 1885 | Intelligence Hub's MQTT broker |

### Update, stop and settings

- **Update:** get the latest files, then run `docker compose up -d --build` again. With Git, run `git pull`. With the ZIP, download it again and extract it over the same folder; in a folder with a different name, the app starts with blank settings. Extracting replaces `.env`, so redo any changes you made there.
- **Base URL:** inside a container, `localhost` means the container itself. So the Base URL defaults to `http://host.docker.internal:8885`, which reaches an Intelligence Hub on the computer running Docker, whether or not the hub is in a container too. For a hub on another computer, enter its address.
- **Settings:** the app's and the hub's are kept in Docker volumes, created the first time you start them, so they survive updates. `docker compose down` removes the containers and keeps the settings. `docker compose down -v` deletes both volumes, including the hub's configuration backups and encryption key.
- **Startup:** the app and the hub start again with Docker, unless you stopped them. On Windows and Mac, turn on **Start Docker Desktop when you sign in** in Docker Desktop's settings. `highbyte-settings` showing as exited is normal: it only copies a file.

### About the Intelligence Hub container

- **License:** the compose file sets `ACCEPT_EULA=Y`, which accepts the [HighByte license agreement](https://www.highbyte.com/hubfs/highbyte_intelligence_hub_eula.pdf). Without a license file the hub runs as a 2-hour trial.
- **No administrator password:** the demo hub's `administrator` user has a blank password, so anyone who can reach ports 45245 or 8885 can log in and change the hub. Only run it on a network you trust. A password you set in the hub won't last, because its users are reloaded from GitHub at every start.
- **Configuration:** `deployment-settings_i3XLocationTracker.json` is copied into the hub's volume, `appdata`, before the hub starts. It tells the hub to load the [demo i3X server config](#demo-i3x-server-config) from this repo on GitHub, not from your local copy. To use another settings file, put it in the repo folder, change `HIGHBYTE_DEPLOYMENT_FILE_NAME` to its name in `.env`, and run `docker compose up -d`.
- **Every start replaces the hub's configuration** with the one on GitHub, so export changes you want to keep. The hub saves what it replaces under `backups` in `appdata`. It can't start without reaching GitHub, so Docker keeps retrying until it can.
- **"Failed to decrypt credentials":** the hub keeps restarting with this error in its log (`docker logs highbyte`) if the config on GitHub holds a password or certificate encrypted by a different hub. After exporting the project from a hub, check that `certificates` near the end of the file is still empty.

## Demo i3X server config

**Using Docker?** The Intelligence Hub container loads this config and its settings by itself, so you can skip this section.

[`intelligencehub-deployment_i3XLocationTracker.json`](intelligencehub-deployment_i3XLocationTracker.json) is an exported **HighByte Intelligence Hub** project configuration. Importing it into a HighByte Intelligence Hub instance stands up an i3X server that simulates live AMR Location data, a quick way to have something for this app to connect to and track without a real AMR fleet.

The simulated AMRs, AMR1 and AMR2, run on Intelligence Hub's own MQTT broker. The `Site1AMR1` and `Site1AMR2` pipelines move each one along a path once a second and publish its position to `Site1/AMRs/AMR1` and `Site1/AMRs/AMR2` through the `i3XLocationTracker_MQTT` connection (`mqtt://localhost:1885`). The Lego robots, AMR3 and AMR4, publish to the same broker from their Wi-Fi backpacks. The `AMR1` to `AMR4` i3X objects read their values from those topics, and Write Command's messages go back out through the broker to each robot's command topic, such as `Site1/AMRs/AMR3/Command`.

Importing the configuration doesn't change any of Intelligence Hub's settings, so these must be set by hand on its **Settings** page: two built-in servers and username/password login enabled, and one setting turned off.

- **MQTT broker:** the robots' Wi-Fi backpacks publish their positions to it and receive commands from it. See [MQTT Broker](https://guide.highbyte.com/release/setup/application_settings/mqtt_broker/) in the HighByte guide. Its default port, 1885, is the one `mqtt_data.py` uses. The backpacks connect without a username, so **Allow Anonymous** must be on, or else give them a broker user.
- **i3X server:** this app connects to it. See [i3X Server](https://guide.highbyte.com/release/configuration/servers/i3x/) in the HighByte guide. It's served by Intelligence Hub's HTTP server (port 8885 by default) and needs a login (see the next item). For **Write Command** to reach the robots, ensure that the **Writes** [pipeline hook](https://guide.highbyte.com/release/configuration/servers/i3x/#pipeline-hooks) is set to `i3XWrites_MQTTTopic` on the i3X Services page (reached from **i3X** in the main menu). The configuration import should add it, along with the pipeline itself: it turns each write's element ID into an MQTT topic, such as `Site1.AMRs.AMR3` into `Site1/AMRs/AMR3/Command`, and publishes the command there.
- **Allow Login Authentication (turn on):** this app logs in with a username and password, which Intelligence Hub doesn't allow by default. Turn this on in the **HTTP Server** settings. See [HTTP Server](https://guide.highbyte.com/release/setup/application_settings/http_server/) in the HighByte guide.
- **HighByte Namespace (turn off):** under **Configuration**, set **Enable HighByte Namespace** to Off. It's on by default, and then Intelligence Hub fills a HighByte node with references to every project item, which also shows up in the i3X hierarchy. Turning it off keeps the i3X server to just your own namespace. See [Configuration](https://guide.highbyte.com/release/setup/application_settings/configuration/) in the HighByte guide.

**Login for this app:** use the username and password of an Intelligence Hub user that has access to i3X, such as the administrative user. Enter them in i3X Location Tracker and click **Connect**. The app saves the password encrypted, so you only enter it once (the Windows service keeps its own copy, so enter it there too). No API key is needed.

## Expected object shape

Objects of type `Location` are expected to expose a current value shaped like:
```json
{
  "Timestamp": 1794143297862,
  "X": 66,
  "Y": 13,
  "Z": 0,
  "Battery": 94,
  "IsMoving": true,
  "Product": "NONE"
}
```
`Timestamp` may be epoch milliseconds or an ISO-8601 string; both are handled.

## i3X REST endpoints used

The i3X paths below are under `/i3x/v1` on the Base URL.

| Endpoint | Purpose |
|---|---|
| `POST /data/v1/login` | Log in to Intelligence Hub for an access token (directly under the Base URL; not part of i3X) |
| `GET /info` | Validate the connection; server name/version/capabilities |
| `GET /objects?typeElementId=...` | Discover objects by type, and list all objects for Write Command |
| `POST /subscriptions` | Open a subscription |
| `POST /subscriptions/register` | Register elements to watch |
| `POST /subscriptions/stream` | Open the SSE push stream |
| `POST /subscriptions/delete` | Tear down a subscription |
| `PUT /objects/value` | Write a command payload to an object |

## Project structure

```
I3XLocationTracker/
├── I3XLocationTracker.Web/
│   ├── Program.cs               Web server: settings, i3X calls, live stream to the page
│   ├── Services/
│   │   ├── HubLogin.cs          Logs in to Intelligence Hub and adds the access token to i3X calls
│   │   ├── I3xClient.cs         HTTP client for the i3X REST API (info, objects, writes, subscriptions, SSE stream)
│   │   └── SettingsService.cs   Loads/saves settings.json; encrypts the password
│   ├── Models/
│   │   ├── I3xModels.cs         i3X request/response shapes + Location reading parsing
│   │   └── AppSettings.cs       Saved settings shape
│   ├── wwwroot/                 Page, styles, and the UI and trajectory chart script (app.js)
│   └── install-service.ps1 / uninstall-service.ps1   Add or remove the Windows service
├── Dockerfile / compose.yaml    Run the app and Intelligence Hub in Docker
├── .env                         Ports and deployment settings file for compose.yaml
├── deployment-settings_i3XLocationTracker.json   Tells the hub which config to load from GitHub
├── intelligencehub-deployment_i3XLocationTracker.json   The demo i3X server config
└── LegoSpikePrimeAMRIntegrationUsingMQTT/   Lego AMR hub and Wi-Fi backpack code
```

---

## Notes & limitations

- Login uses HighByte's own `/data/v1/login`, which isn't part of the i3X standard, so i3X servers from other vendors only work if they need no login and serve i3X at `/i3x/v1`.
- Over an `http://` Base URL the password is sent to Intelligence Hub unencrypted, and so is the password you type into this page. Keep both on a network you trust.
- The Windows service keeps its settings and password under `C:\Windows\ServiceProfiles\LocalService\AppData\Roaming\I3XLocationTracker`.
- On Windows, the encrypted password is tied to one account and machine, so copying `settings.json` elsewhere won't bring a usable password with it.
- The 10-minute rolling window and the 8-color palette are set at the top of `wwwroot/app.js`. Objects beyond the eighth are drawn in gray.
- If `Connect` works but `Discover` or `Start Tracking` fails with 401, Intelligence Hub isn't accepting that user's access token for i3X.

---

## Appendix: Lego Spike Prime AMR code

[`LegoSpikePrimeAMRIntegrationUsingMQTT/`](LegoSpikePrimeAMRIntegrationUsingMQTT/) contains the code for physical Lego AMRs that this app can track and command:

- **`Pybricks/`**: the **Lego Spike Prime [Pybricks](https://pybricks.com/) Python code** for the hub (`amr3_pybricks.py`, `amr4_pybricks.py`). The folder also has Lego Color Sensor versions, `arm3_color_sensor_pybricks.py` and `arm4_color_sensor_pybricks.py` (see [the appendix](#appendix-lego-color-sensor-versions-of-the-hub-code)). It drives the motors and sensors and talks to the Wi-Fi backpack over UART on port A.
  Each robot follows a line with an **LMS line sensor** on port D, connected through an LMS-LPUP cable. The code imports its library, which isn't included in the repo: download `line_sensor_pybricks.py` from [AntonsMindstorms/lms-line-sensor](https://github.com/AntonsMindstorms/lms-line-sensor) and add it to the same Pybricks project, or the program won't start. Press any hub button while it runs to recalibrate the sensor. If a robot steers away from the line instead of along it, set `LINE_DIRECTION = -1`.
- **`WifiCard/`**: the **ESP8266 Wi-Fi Backpack MicroPython code** (`boot.py`, `main.py`). It joins Wi-Fi, then bridges the hub to an MQTT broker. It publishes position and status, and subscribes to `Site1/AMRs/AMR1/Command`. Wi-Fi and broker settings are in `wifi_data.py` and `mqtt_data.py`.
  - **Reference:** much of the information behind this code came from [acceber1473/ThingWorxAnalytics](https://github.com/acceber1473/ThingWorxAnalytics), which connects Lego Spike Prime robots to PTC ThingWorx over MQTT using an ESP8266 Wi-Fi backpack. It includes setup steps for the ESP8266.
  - To load this code onto the ESP8266 over USB you need two Windows tools. They aren't included in the repo, so download them:
    - **CH341 USB-to-serial driver** (`CH341SER.ZIP`), from SparkFun's [How to Install CH340 Drivers](https://learn.sparkfun.com/tutorials/how-to-install-ch340-drivers/windows-710) guide. It's the Windows driver for the backpack's CH341 chip. Unzip it and run `CH341SER\SETUP.EXE`, and the ESP8266 shows up as a COM port.
    - **Thonny** (`thonny-5.0.1-windows-portable-x64.zip`), from [thonny.org](https://thonny.org/). It's a Python IDE used to set up, configure and edit MicroPython on the ESP8266. The portable version needs no install: unzip it and run `thonny.exe`. In Thonny, choose **MicroPython (ESP8266)** and the backpack's COM port as the interpreter, then open, edit and save `boot.py`, `main.py`, `wifi_data.py` and `mqtt_data.py` on the device.
- **`MQTTMessages.txt`**: sample MQTT topics and payloads, including the `{"Command":"GO","Color":"BLUE"}` style command messages that the **Write Command** panel sends.

### Bill of materials

Everything needed to build and run one Lego Spike Prime AMR. This project runs two of them, AMR3 and AMR4.

**Hardware, per robot**

| Item | Qty | Used for | Where to get it |
|---|---|---|---|
| [LEGO Education SPIKE Prime set](https://education.lego.com/en-us/products/lego-education-spike-prime-set/45678) (45678) | 1 | The hub, battery, motors, force sensor, distance sensor and bricks for the robot's body | LEGO Education |
| SPIKE Prime motors | 2 | Left and right drive wheels, on ports C and E | In the set |
| SPIKE Prime force sensor (AMR3) or distance sensor (AMR4) | 1 | The bumper or obstacle sensor, on port F | In the set |
| Wemos D1 mini-style ESP8266 board | 1 | The Wi-Fi backpack | [Amazon](https://www.amazon.com/ESP8266-ESP-12-ESP-12F-NodeMcu-Module/dp/B07V84VWSM) |
| LMS line sensor | 1 | Following the line, on port D | [Anton's Mindstorms](https://github.com/AntonsMindstorms/lms-line-sensor) |
| LMS-LPUP cable | 2 | One connects the line sensor to the hub; the other is soldered to the backpack and plugs into port A (see [the wiring](#wi-fi-backpack-hardware)) | Anton's Mindstorms |
| USB cable for the backpack | 1 | Loading MicroPython code onto the ESP8266 | Most D1 mini boards take micro-USB |

**Tools and supplies**

| Item | Used for |
|---|---|
| Soldering iron and solder | Soldering the Lego cable to the backpack's TX, RX, G and 5V pins |
| Dark tape or a printed line | The track the robots follow |

**Software and services**

| Item | Used for | Where to get it |
|---|---|---|
| Pybricks firmware and editor | Running `amr3_pybricks.py` / `amr4_pybricks.py` on the hub | [pybricks.com](https://pybricks.com/) |
| `line_sensor_pybricks.py` | The LMS line sensor library the hub code imports | [AntonsMindstorms/lms-line-sensor](https://github.com/AntonsMindstorms/lms-line-sensor) |
| MicroPython firmware for the ESP8266 | Running the backpack code (`boot.py`, `main.py`) | [micropython.org](https://micropython.org/download/ESP8266_GENERIC/) |
| CH341 USB-to-serial driver | Connecting the backpack to Windows over USB | [SparkFun's guide](https://learn.sparkfun.com/tutorials/how-to-install-ch340-drivers/windows-710) |
| Thonny | Loading and editing the backpack code | [thonny.org](https://thonny.org/) |
| 2.4 GHz Wi-Fi network | The backpack's connection; the ESP8266 has no 5 GHz | Your network |
| MQTT broker | Passing positions and commands between the robots and the i3X server; set in `mqtt_data.py` (this project uses port 1885) | Built into HighByte Intelligence Hub, below |
| HighByte Intelligence Hub 4.5 | The MQTT broker and the i3X server that turns the MQTT data into `Location` objects ([demo config](#demo-i3x-server-config)) | [HighByte](https://www.highbyte.com/) |
| .NET 8 SDK and this app | Tracking and commanding the robots in a browser | [dotnet.microsoft.com](https://dotnet.microsoft.com/download/dotnet/8.0) |

### Wi-Fi backpack hardware

<img src="LegoSpikePrimeAMRIntegrationUsingMQTT/wifi-backpack.jpg" alt="Close-up of the Wi-Fi backpack: a Wemos D1 mini-style ESP8266 board with wires soldered to its TX, RX, G and 5V pins" width="360">

The backpack is a **Wemos D1 mini-style ESP8266 board**: an ESP-12 module (marked `ESP8266MOD`) on a small board with a USB port and a CH340 USB-to-serial chip, which is why it needs the CH341 driver above. Its pins are labelled TX, RX, D1 to D8, A0, RST, G, 5V and 3V3.

One end of an LMS-LPUP cable (a Lego Spike Prime LPF2 cable) is soldered to four of those pins, and its other end plugs into **port A** on the hub. The hub and backpack talk over UART at 115200 baud: `UARTDevice(Port.A, baudrate=115200)` in the Pybricks code and `UART(0, 115200)` (the board's TX and RX pins) in `boot.py`.

The Lego cable has six wires. The backpack uses four of them:

<img src="LegoSpikePrimeAMRIntegrationUsingMQTT/backpack-cable.svg" alt="Chart of the six wires from Spike Prime port A to the Wi-Fi backpack: pins 1 and 2 not connected, pin 3 to G, pin 4 to 5V, pin 5 to RX and pin 6 to TX" width="820">

| Pin | Wire color | Name | What it does | Backpack pin |
|---|---|---|---|---|
| 1 | White | M1 | Motor power. Drives a motor's terminal 1; not needed for a serial device. | Not connected |
| 2 | Black | M2 | Motor power. Drives a motor's terminal 2; not needed for a serial device. | Not connected |
| 3 | Red | GND | Ground, shared by the hub and the backpack. | G |
| 4 | Green | VCC | 3.3V power from the hub. | 5V |
| 5 | Yellow | ID1 | Hub TX: serial data from the hub to the backpack. | RX |
| 6 | Blue | ID2 | Hub RX: serial data from the backpack to the hub. | TX |

Pin names, functions and wire colors are from the [Pybricks UART device pinout](https://docs.pybricks.com/en/latest/iodevices/uartdevice.html). Pybricks warns to note the connector's orientation when wiring. The colors are for a standard Lego cable; a cable like the one in the photo above may have different colors, so go by pin number.

- TX and RX cross over: the hub's TX (pin 5) goes to the backpack's RX, and the backpack's TX goes to the hub's RX (pin 6).
- The hub's 3.3V goes into the board's 5V pin and through the board's regulator.
- M1 and M2 are left unconnected. Pybricks can switch battery power onto them for some devices, which could damage the backpack.
- The ESP8266's UART0 is shared with the USB port, so it's safest to unplug the backpack from the hub while loading code with Thonny.

> **Note:** `WifiCard/wifi_data.py` contains a plaintext Wi-Fi network name and password, and `mqtt_data.py` an internal broker IP. Change them to match your own network before flashing the backpack.

---

## Appendix: Lego Color Sensor versions of the hub code

[`arm3_color_sensor_pybricks.py`](LegoSpikePrimeAMRIntegrationUsingMQTT/Pybricks/arm3_color_sensor_pybricks.py) and [`arm4_color_sensor_pybricks.py`](LegoSpikePrimeAMRIntegrationUsingMQTT/Pybricks/arm4_color_sensor_pybricks.py), in the same `Pybricks/` folder, are earlier Pybricks versions of the hub code. They follow the line with the **Lego Color Sensor** from the SPIKE Prime set instead of the LMS line sensor. `arm3_color_sensor_pybricks.py` pairs with `amr3_pybricks.py` (force sensor bumper), and `arm4_color_sensor_pybricks.py` with `amr4_pybricks.py` (distance sensor).

Both pairs use the same ports (motors on C and E, line sensor on D, bumper or distance sensor on F, backpack on A), the same odometry and the same GO/STOP and RED/BLUE commands. They start stopped and wait for **GO**. What differs:

| | Color Sensor versions | This project (`amr3_pybricks.py`, `amr4_pybricks.py`) |
|---|---|---|
| **Line sensor on port D** | Lego Color Sensor, in the SPIKE Prime set | LMS line sensor, connected through an LMS-LPUP cable |
| **Extra library** | None | `line_sensor_pybricks.py` from [AntonsMindstorms/lms-line-sensor](https://github.com/AntonsMindstorms/lms-line-sensor) |
| **Line following** | Steers by how far the reflected light is from 50%: `(reflection() - 50) * 2` (force sensor version) or `* 3` (distance sensor version) | Steers by the line's position under the sensor (about -127 to 127), with proportional and derivative gains `KP = 0.6`, `KD = 0.2` |
| **Losing the line** | No way to tell; keeps steering by the reflection | Keeps the last steering to swing back onto the line |
| **Calibration** | None | Loads the sensor's saved calibration; pressing a hub button recalibrates |
| **Hub display** | The robot's name, then an X for STOP and an arrow for GO | The robot's name, then the shape of the line under the sensor |
| **Name on the display** | `AMR2` (arm3), `AMR1` (arm4) | `AMR3`, `AMR4` |
| **Message to the backpack** | `{"x": ..., "z": ...}`, built by hand | `{"X", "Y", "Color", "Battery", "Speed"}`, built with `ujson` |
| **Reply from the backpack** | Takes `x` and `z` from the reply as the robot's new position | Ignores any position in the reply; the hub's own odometry is the position |
| **Force sensor pressed** | Stops the wheels and ends the program | Sets the speed to 0 and keeps running and reporting, so **GO** starts it again |
| **Obstacle within 4 cm** | Stops the wheels; if the obstacle stays for about 500 loops, ends the program | Stops steering and, after about 500 loops, sets the speed to 0 and keeps running, so **GO** starts it again |
| **Left motor** | Set up as counterclockwise, so forward is a positive speed | Run with a negative speed, and its wheel distance negated in the odometry |

**Choosing between them**

- **Color Sensor versions:** need nothing beyond the SPIKE Prime set, the backpack and its cable. The Color Sensor only sees one spot, so they follow the edge of the line, and they can lose it on tight curves.
- **LMS line sensor versions:** cost an LMS line sensor and a second LMS-LPUP cable, plus the library. They see across the line, so they steer more smoothly and recover when they drift off it.
- **Messages:** Use the hub code that matches the backpack and the Intelligence Hub pipelines. The Color Sensor versions send lowercase `x` and `z` and expect a position back, so the topics and fields in this project's demo configuration won't match them without changes.

---

## Appendix: LMS-ESP32 board as an alternative backpack

This project's Wi-Fi backpack is a Wemos D1 mini-style ESP8266 board with a hand-soldered Lego cable. It's cheap, and wiring it yourself is a good lesson in how the hub's port works. If you'd rather not solder, Anton's Mindstorms' [LMS-ESP32 v2.0 board](https://www.antonsmindstorms.com/product/powerful-lms-esp32-board-for-spike-and-mindstorms/) can do the same job. The backpack code in this repo hasn't been ported to it or tested on it; this appendix explains what that would take.

**What the board offers** (from Anton's [product page](https://www.antonsmindstorms.com/product/powerful-lms-esp32-board-for-spike-and-mindstorms/) and [pinout](https://www.antonsmindstorms.com/docs/lms-esp32-v2-pinout/)):

- An ESP32 (ESP32-PICO-V3-02) with Wi-Fi and Bluetooth, pre-flashed with MicroPython 1.24.
- It plugs straight into a SPIKE Prime port with the included Lego (LPUP) cable, so there's no soldering. With Pybricks, the hub talks to it over UART, the same way this project's hub code talks to the ESP8266 backpack.
- USB-C for loading code. Anton says no driver is needed, and firmware updates are flashed from Chrome at [firmware.antonsmindstorms.com](https://firmware.antonsmindstorms.com/).
- It costs about €45, compared with a few dollars for a D1 mini board.

**What would change**

| Part | ESP8266 backpack (this project) | LMS-ESP32 v2.0 |
|---|---|---|
| Hub code (`amr3_pybricks.py`, `amr4_pybricks.py`) | `UARTDevice(Port.A, baudrate=115200)` | No change expected |
| Serial port in `boot.py` | `UART(0, ...)`, shared with USB, so `uos.dupterm` switches the REPL on and off | A separate UART on GPIO 7 and 8, which connect to the hub port; UART0 stays on USB, so the `uos.dupterm` lines can go |
| Wi-Fi and MQTT in `main.py` | `network` and `umqtt.simple` | The same, if `umqtt.simple` is on the board; if not, copy `umqttsimple.py` onto it |
| Connection to the hub | Soldered 6-wire Lego cable ([wiring](#wi-fi-backpack-hardware)) | Included Lego cable |
| Loading code | CH341 driver and Thonny | USB-C with Thonny or [Viper IDE](https://viper-ide.org/) |

The serial port change would look something like this. Anton's own libraries read the hub pins from the board's `lms_esp32` module rather than hard-coding them:

```python
from lms_esp32 import RX_PIN, TX_PIN
uart = machine.UART(2, 115200, tx=TX_PIN, rx=RX_PIN, timeout=50)
```

**Check before relying on it**

- **Power from the hub:** the ESP8266 backpack runs from the port's 3.3V pin. Check in Anton's docs how the LMS-ESP32 is powered from a SPIKE Prime port when it isn't on USB.
- **MQTT library:** check that `umqtt.simple` is in the board's firmware. Anton's own [MQTT example](https://github.com/antonvh/MQTT-LEGO-LMS-ESP32) copies `umqttsimple.py` onto the board.

---

## Appendix: Installing on Windows without Docker

[Docker](#run-it) is much easier. Use these steps only if you can't run it. You need the .NET 8 SDK.

### 1. Install Intelligence Hub

Follow [Installation](https://guide.highbyte.com/release/setup/installation/) in the HighByte guide, then import the [demo i3X server config](#demo-i3x-server-config) and change the settings listed there.

### 2. Run the app

In the repo folder:

```bash
dotnet run --project I3XLocationTracker.Web
```

Then open <http://localhost:5085>, or `http://<this-computer's-IP>:5085` from another computer or a phone on the same network. Windows Firewall must allow inbound TCP port 5085. The [test program warning](#run-it) applies here too.

### 3. Optional: run it as a Windows service

To keep the app running without a logged-in user, run this from an **administrator** PowerShell in the repo folder. Run it again to update the service after code changes.

```powershell
powershell -ExecutionPolicy Bypass -File .\I3XLocationTracker.Web\install-service.ps1
```

It builds the app, installs it to `C:\Program Files\I3X Location Tracker Web`, and registers the `I3XLocationTrackerWeb` service to start with Windows and restart on failure.

The service runs as the low-privilege LocalService account, so it keeps its own settings and password, separate from yours. The first time, open the page, enter your Intelligence Hub password (and username, if it isn't `administrator`) and click **Connect**. Port 5085 must be free, so stop any copy started with `dotnet run` first.

To remove it, run `uninstall-service.ps1` the same way.
