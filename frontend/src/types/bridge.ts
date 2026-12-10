export type DeviceKind =
  | "Bluetooth"
  | "WiredHeadphones"
  | "Speaker"
  | "Usb"
  | "Hdmi"
  | "Virtual"
  | "Other";

export type RoutingMode = "VirtualHub" | "LoopbackMirror";
export type ThemeMode = "Light" | "Dark" | "System";
export type ChannelConnectionState = "Idle" | "Connected" | "Reconnecting" | "Error";

export interface AudioDeviceInfo {
  id: string;
  name: string;
  kind: DeviceKind;
  sampleRate: number;
  channels: number;
  isDefault: boolean;
  isVirtual: boolean;
  isVirtualHubCandidate?: boolean;
  isBluetooth: boolean;
  pairedCaptureDeviceId?: string | null;
  useLoopbackCapture: boolean;
  isVbCable: boolean;
}

export interface OutputConfig {
  deviceId?: string | null;
  volumePercent: number;
  muted: boolean;
  delayMs: number;
}

export interface OutputRuntimeState {
  deviceId?: string | null;
  deviceName?: string | null;
  volumePercent: number;
  muted: boolean;
  delayMs: number;
  sampleRate: number;
  connectionState: ChannelConnectionState;
  volumeControllable: boolean;
  delayControllable: boolean;
  driftPpm: number;
}

export interface AudioPreset {
  id: string;
  name: string;
  outputADeviceId?: string | null;
  outputBDeviceId?: string | null;
  outputAVolume: number;
  outputBVolume: number;
  outputADelayMs: number;
  outputBDelayMs: number;
  isBuiltIn: boolean;
}

export interface AppSettings {
  mode: RoutingMode;
  virtualDeviceId?: string | null;
  outputA: OutputConfig;
  outputB: OutputConfig;
  bufferMs: number;
  theme: ThemeMode;
  startWithWindows: boolean;
  globalHotkeyEnabled: boolean;
  globalHotkey: string;
  presets: AudioPreset[];
}

export interface RecoveryState {
  previousDefaultDeviceId: string;
  previousDefaultDeviceName: string;
  virtualDeviceId: string;
  savedAtUtc: string;
}

export interface EngineSnapshot {
  isRunning: boolean;
  mode: RoutingMode;
  captureSampleRate: number;
  bufferMs: number;
  statusText: string;
  activeVirtualDeviceId?: string | null;
  virtualDriverAvailable: boolean;
  vbCableAvailable: boolean;
  pendingRecovery?: RecoveryState | null;
  outputA: OutputRuntimeState;
  outputB: OutputRuntimeState;
  devices: AudioDeviceInfo[];
  virtualDevices: AudioDeviceInfo[];
  settings: AppSettings;
}

export interface LevelMeterPayload {
  peakA: number;
  rmsA: number;
  peakB: number;
  rmsB: number;
  driftPpmA: number;
  driftPpmB: number;
}

export type SyncRole = "Idle" | "Host" | "Guest";
export type SyncContentMode = "Track" | "LiveSystemAudio";
export type SyncTransportMode = "Wifi" | "Bluetooth";

export interface RadarPeer {
  deviceId: string;
  name: string;
  platform: string;
  role: string;
  mode: string;
  transport: string;
  address: string;
  tcpPort: number;
  httpPort: number;
  udpPort: number;
  trackTitle?: string | null;
  isPlaying: boolean;
  lastSeenUtcMs: number;
}

export interface ConnectedGuestInfo {
  deviceId: string;
  name: string;
  platform: string;
  transport: string;
  rttMs: number;
}

export interface SyncTrackInfo {
  id: string;
  title: string;
  durationMs: number;
  sizeBytes: number;
  mime: string;
  httpPath: string;
}

export interface SyncSnapshot {
  deviceId: string;
  deviceName: string;
  transport: SyncTransportMode;
  role: SyncRole;
  contentMode: SyncContentMode;
  isPlaying: boolean;
  positionMs: number;
  syncOffsetMs: number;
  guestVolumePercent: number;
  guestMuted: boolean;
  rttMs: number;
  clockOffsetMs: number;
  bluetoothAvailable: boolean;
  localIps: string[];
  currentTrack?: SyncTrackInfo | null;
  connectedHostName?: string | null;
  connectedHostPlatform?: string | null;
  connectedHostTransport?: string | null;
  radarPeers: RadarPeer[];
  guests: ConnectedGuestInfo[];
}

export interface ToastMessage {
  id: string;
  kind: "info" | "success" | "warning" | "error";
  title: string;
  detail?: string | null;
}

declare global {
  interface Window {
    chrome?: {
      webview?: {
        postMessage: (msg: unknown) => void;
        addEventListener: (type: "message", listener: (ev: MessageEvent) => void) => void;
        removeEventListener: (type: "message", listener: (ev: MessageEvent) => void) => void;
      };
    };
  }
}

type Listener = {
  onState: (s: EngineSnapshot) => void;
  onSyncState?: (s: SyncSnapshot) => void;
  onLevels: (l: LevelMeterPayload) => void;
  onToast: (t: ToastMessage) => void;
};

class HostBridge {
  private pending = new Map<string, { resolve: (v: unknown) => void; reject: (e: Error) => void }>();
  private listeners = new Set<Listener>();
  private mockState: EngineSnapshot;
  private mockTimer?: number;

  constructor() {
    this.mockState = createBrowserMockState();

    if (window.chrome?.webview) {
      window.chrome.webview.addEventListener("message", (event: MessageEvent) => {
        const msg = typeof event.data === "string" ? JSON.parse(event.data) : event.data;
        if (msg?.type === "response") {
          const entry = this.pending.get(msg.id);
          if (entry) {
            this.pending.delete(msg.id);
            if (msg.ok) entry.resolve(msg.data);
            else entry.reject(new Error(msg.error || "خطای نامشخص"));
          }
        } else if (msg?.type === "event") {
          if (msg.event === "stateChanged") {
            this.listeners.forEach((l) => l.onState(msg.data));
          } else if (msg.event === "syncStateChanged") {
            this.listeners.forEach((l) => l.onSyncState?.(msg.data));
          } else if (msg.event === "levels") {
            this.listeners.forEach((l) => l.onLevels(msg.data));
          } else if (msg.event === "toast") {
            this.listeners.forEach((l) => l.onToast(msg.data));
          }
        }
      });
    } else {
      this.mockTimer = window.setInterval(() => {
        if (this.mockState.isRunning) {
          this.listeners.forEach((l) =>
            l.onLevels({
              peakA: 0.3 + Math.random() * 0.45,
              rmsA: 0.25,
              peakB: 0.28 + Math.random() * 0.45,
              rmsB: 0.22,
              driftPpmA: 12,
              driftPpmB: -8
            })
          );
        }
      }, 60);
    }
  }

  subscribe(listener: Listener): () => void {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
      if (this.listeners.size === 0 && this.mockTimer) {
        clearInterval(this.mockTimer);
      }
    };
  }

  async invoke<T = EngineSnapshot>(action: string, payload?: Record<string, unknown>): Promise<T> {
    if (window.chrome?.webview) {
      const id = `${Date.now()}-${Math.random().toString(36).slice(2, 9)}`;
      return new Promise<T>((resolve, reject) => {
        const timeoutId = window.setTimeout(() => {
          if (this.pending.delete(id)) {
            reject(new Error("زمان پاسخ‌گویی موتور صوتی به پایان رسید. لطفاً دوباره تلاش کنید."));
          }
        }, 10000);

        this.pending.set(id, {
          resolve: (v) => {
            window.clearTimeout(timeoutId);
            resolve(v as T);
          },
          reject: (err) => {
            window.clearTimeout(timeoutId);
            reject(err);
          }
        });

        window.chrome!.webview!.postMessage({ id, action, payload });
      });
    }

    return this.handleMockAction(action, payload) as T;
  }

  private handleMockAction(action: string, payload?: Record<string, unknown>): unknown {
    const s = structuredClone(this.mockState);
    switch (action) {
      case "getState":
      case "refreshDevices":
        return s;
      case "start":
        s.isRunning = true;
        s.statusText = "پخش دوگانه فعال";
        s.outputA.connectionState = "Connected";
        s.outputB.connectionState = "Connected";
        break;
      case "stop":
        s.isRunning = false;
        s.statusText = "متوقف";
        s.outputA.connectionState = "Idle";
        s.outputB.connectionState = "Idle";
        break;
      case "toggle":
        return this.handleMockAction(s.isRunning ? "stop" : "start");
      case "setMode":
        s.settings.mode = (payload?.mode as RoutingMode) || "LoopbackMirror";
        s.mode = s.settings.mode;
        s.outputA.delayControllable = s.mode === "VirtualHub";
        break;
      case "setOutputDevice": {
        const ch = payload?.channel;
        const id = String(payload?.deviceId || "");
        const dev = s.devices.find((d) => d.id === id);
        if (ch === "A") {
          s.settings.outputA.deviceId = id;
          s.outputA.deviceId = id;
          s.outputA.deviceName = dev?.name;
        } else {
          s.settings.outputB.deviceId = id;
          s.outputB.deviceId = id;
          s.outputB.deviceName = dev?.name;
        }
        break;
      }
      case "setVolume":
        if (payload?.channel === "A") {
          s.settings.outputA.volumePercent = Number(payload.volume);
          s.outputA.volumePercent = Number(payload.volume);
        } else {
          s.settings.outputB.volumePercent = Number(payload?.volume ?? 100);
          s.outputB.volumePercent = Number(payload?.volume ?? 100);
        }
        break;
      case "setMuted":
        if (payload?.channel === "A") {
          s.settings.outputA.muted = Boolean(payload.muted);
          s.outputA.muted = Boolean(payload.muted);
        } else {
          s.settings.outputB.muted = Boolean(payload?.muted);
          s.outputB.muted = Boolean(payload?.muted);
        }
        break;
      case "setDelay":
        if (payload?.channel === "A") {
          s.settings.outputA.delayMs = Number(payload.delayMs);
          s.outputA.delayMs = Number(payload.delayMs);
        } else {
          s.settings.outputB.delayMs = Number(payload?.delayMs ?? 0);
          s.outputB.delayMs = Number(payload?.delayMs ?? 0);
        }
        break;
      case "swapOutputs": {
        const oldA = s.outputA;
        s.outputA = s.outputB;
        s.outputB = oldA;
        break;
      }
      case "setTheme":
        s.settings.theme = (payload?.theme as ThemeMode) || "Light";
        break;
      case "getSyncState":
      case "refreshRadar":
        return createMockSyncState();
      default:
        break;
    }
    this.mockState = s;
    this.listeners.forEach((l) => l.onState(s));
    return s;
  }
}

function createBrowserMockState(): EngineSnapshot {
  const devices: AudioDeviceInfo[] = [
    {
      id: "mock-realtek",
      name: "Speakers / Wired Headphones (Realtek Audio)",
      kind: "WiredHeadphones",
      sampleRate: 48000,
      channels: 2,
      isDefault: true,
      isVirtual: false,
      isBluetooth: false,
      useLoopbackCapture: false,
      isVbCable: false
    },
    {
      id: "mock-bt-buds",
      name: "Sony WH-1000XM5 Stereo (Bluetooth 5.3)",
      kind: "Bluetooth",
      sampleRate: 44100,
      channels: 2,
      isDefault: false,
      isVirtual: false,
      isBluetooth: true,
      useLoopbackCapture: false,
      isVbCable: false
    }
  ];

  return {
    isRunning: false,
    mode: "LoopbackMirror",
    captureSampleRate: 48000,
    bufferMs: 20,
    statusText: "متوقف",
    virtualDriverAvailable: false,
    vbCableAvailable: false,
    outputA: {
      deviceId: devices[0].id,
      deviceName: devices[0].name,
      volumePercent: 100,
      muted: false,
      delayMs: 0,
      sampleRate: 48000,
      connectionState: "Idle",
      volumeControllable: true,
      delayControllable: false,
      driftPpm: 0
    },
    outputB: {
      deviceId: devices[1].id,
      deviceName: devices[1].name,
      volumePercent: 100,
      muted: false,
      delayMs: 0,
      sampleRate: 44100,
      connectionState: "Idle",
      volumeControllable: true,
      delayControllable: true,
      driftPpm: 0
    },
    devices,
    virtualDevices: [],
    settings: {
      mode: "LoopbackMirror",
      outputA: { deviceId: devices[0].id, volumePercent: 100, muted: false, delayMs: 0 },
      outputB: { deviceId: devices[1].id, volumePercent: 100, muted: false, delayMs: 0 },
      bufferMs: 20,
      theme: "Light",
      startWithWindows: false,
      globalHotkeyEnabled: true,
      globalHotkey: "Ctrl+Alt+D",
      presets: [
        {
          id: "builtin-movie-bt",
          name: "فیلم دو نفره (سیمی + بلوتوث)",
          outputAVolume: 100,
          outputBVolume: 100,
          outputADelayMs: 150,
          outputBDelayMs: 0,
          isBuiltIn: true
        }
      ]
    }
  };
}

function createMockSyncState(): SyncSnapshot {
  return {
    deviceId: "mock-win-1",
    deviceName: "موج لیمویی",
    transport: "Wifi",
    role: "Idle",
    contentMode: "Track",
    isPlaying: false,
    positionMs: 0,
    syncOffsetMs: 0,
    guestVolumePercent: 100,
    guestMuted: false,
    rttMs: 0,
    clockOffsetMs: 0,
    bluetoothAvailable: true,
    localIps: ["192.168.1.42"],
    radarPeers: [
      {
        deviceId: "mock-android-1",
        name: "آوای آبی",
        platform: "android",
        role: "host",
        mode: "track",
        transport: "wifi",
        address: "192.168.1.85",
        tcpPort: 48621,
        httpPort: 48622,
        udpPort: 48623,
        trackTitle: "Demo Song",
        isPlaying: false,
        lastSeenUtcMs: Date.now()
      }
    ],
    guests: []
  };
}

export const hostBridge = new HostBridge();
