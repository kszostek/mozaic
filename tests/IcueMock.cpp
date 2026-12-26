// A stand-in for the iCUE SDK library (iCUESDK.x64_2019.dll) for icue-test.ps1 and input-test.ps1: no Corsair keyboard
// and no iCUE needed. The structures follow iCUESDK.h, so mistakes in Mozaic's declarations show up here.
//
// icue-mock.txt next to the library says what iCUE does: absent, refused, nokeyboard or connected (read all the time).
// icue-mock.log gets a line per call; "set" lists the LEDs as id=RRGGBBAA.
#include <windows.h>
#include <share.h>
#include <stdio.h>
#include <string.h>

#define API extern "C" __declspec(dllexport)

typedef char DeviceId[128];
struct Version { int major, minor, patch; };
struct SessionStateChanged { int state; Version client, server, host; };
struct DeviceInfo { int type; DeviceId id; char serial[128]; char model[128]; int ledCount, channelCount; };
struct LedPosition { unsigned int id; double cx, cy; };
struct LedColor { unsigned int id; unsigned char r, g, b, a; };
struct DeviceEvent { DeviceId deviceId; bool isConnected; };
struct Event { int id; const DeviceEvent* device; };
static_assert(sizeof(DeviceInfo) == 396 && sizeof(LedPosition) == 24 && sizeof(LedColor) == 8 && sizeof(SessionStateChanged) == 40, "layout");

typedef void (*StateHandler)(void* context, const SessionStateChanged* e);
typedef void (*EventHandler)(void* context, const Event* e);

enum { Success = 0, NotConnected = 1, InvalidArguments = 4, DeviceNotFound = 6 };
enum { Closed = 1, Connecting = 2, Timeout = 3, Refused = 4, Lost = 5, Connected = 6 };

static const char* Id = "{mock-keyboard}";
static char s_folder[MAX_PATH];
static StateHandler s_onState;
static EventHandler s_onEvent;
static void *s_stateContext, *s_eventContext;
static volatile int s_state = Closed;
static volatile bool s_keyboard, s_run;
static HANDLE s_thread;
static CRITICAL_SECTION s_lock;

static void Log(const char* text)
{
    char path[MAX_PATH + 20];
    sprintf_s(path, "%sicue-mock.log", s_folder);
    EnterCriticalSection(&s_lock);
    FILE* f = _fsopen(path, "a", _SH_DENYNO);
    if (f) { fprintf(f, "%s\n", text); fclose(f); }
    LeaveCriticalSection(&s_lock);
}

BOOL WINAPI DllMain(HINSTANCE dll, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        InitializeCriticalSection(&s_lock);
        GetModuleFileNameA(dll, s_folder, MAX_PATH);
        *(strrchr(s_folder, '\\') + 1) = 0;
    }
    return TRUE;
}

static void SetState(int state)
{
    if (s_state == state) return;
    s_state = state;
    SessionStateChanged e = { state, { 4, 0, 84 } };
    if (state == Connected) { e.server = { 4, 0, 84 }; e.host = { 5, 45, 71 }; }
    char text[40];
    sprintf_s(text, "state %d", state);
    Log(text);
    if (s_onState) s_onState(s_stateContext, &e);
}

static DWORD WINAPI Run(void*)
{
    char path[MAX_PATH + 20];
    sprintf_s(path, "%sicue-mock.txt", s_folder);
    while (s_run)
    {
        char word[32] = "absent";
        FILE* f = _fsopen(path, "r", _SH_DENYNO);
        if (f) { if (fscanf_s(f, "%31s", word, (unsigned)sizeof(word)) != 1) word[0] = 0; fclose(f); }
        bool keyboard = !strcmp(word, "connected");
        if (keyboard || !strcmp(word, "nokeyboard"))
        {
            SetState(Connected);
            if (keyboard != s_keyboard)
            {
                s_keyboard = keyboard;
                DeviceEvent d = {};
                strcpy_s(d.deviceId, Id);
                d.isConnected = keyboard;
                Event e = { 1, &d };
                if (s_onEvent) s_onEvent(s_eventContext, &e);
            }
        }
        else if (word[0])
        {
            if (s_state == Connected) SetState(Lost);
            s_keyboard = false;
            SetState(!strcmp(word, "refused") ? Refused : Timeout);
        }
        Sleep(50);
    }
    return 0;
}

API int CorsairConnect(StateHandler onState, void* context)
{
    if (!onState) return InvalidArguments;
    Log("connect");
    s_onState = onState;
    s_stateContext = context;
    s_run = true;
    SetState(Connecting);
    s_thread = CreateThread(nullptr, 0, Run, nullptr, 0, nullptr);
    return Success;
}

API int CorsairDisconnect()
{
    s_run = false;
    WaitForSingleObject(s_thread, 1000);
    s_onState = nullptr;
    s_onEvent = nullptr;
    s_state = Closed;
    s_keyboard = false;
    Log("disconnect");
    return Success;
}

API int CorsairSubscribeForEvents(EventHandler onEvent, void* context)
{
    if (s_state != Connected) return NotConnected;
    s_onEvent = onEvent;
    s_eventContext = context;
    return Success;
}

API int CorsairSetLayerPriority(unsigned int priority)
{
    char text[40];
    sprintf_s(text, "priority %u", priority);
    Log(text);
    return s_state == Connected ? Success : NotConnected;
}

API int CorsairGetDevices(const int* typeMask, int sizeMax, DeviceInfo* devices, int* size)
{
    if (s_state != Connected) return NotConnected;
    if (!typeMask || !devices || !size || sizeMax < 1) return InvalidArguments;
    *size = 0;
    if (!s_keyboard || !(*typeMask & 1)) return Success;
    DeviceInfo d = {};
    d.type = 1;
    strcpy_s(d.id, Id);
    strcpy_s(d.model, "MOCK RGB");
    d.ledCount = 116;
    devices[0] = d;
    *size = 1;
    return Success;
}

API int CorsairGetLedPositions(const char* id, int sizeMax, LedPosition* leds, int* size)
{
    if (s_state != Connected) return NotConnected;
    if (!id || strcmp(id, Id)) return DeviceNotFound;
    int n = 0;
    auto add = [&](unsigned int led) { if (n < sizeMax) leds[n++] = { led, led * 19.0, 1.5 }; };
    for (unsigned int i = 1; i <= 75; i++) if (i != 56) add(i);  // an ANSI keyboard: no key next to the left Shift
    for (unsigned int i = 84; i <= 96; i++) add(i);
    for (unsigned int i = 99; i <= 124; i++) add(i);
    add(0x10001); // G1
    add(0x30001); // the logo
    *size = n;
    return Success;
}

API int CorsairSetLedColors(const char* id, int size, const LedColor* colors)
{
    if (s_state != Connected) return NotConnected;
    if (!id || strcmp(id, Id) || !s_keyboard) return DeviceNotFound;
    static char text[16384];
    int n = sprintf_s(text, "set");
    for (int i = 0; i < size; i++)
        n += sprintf_s(text + n, sizeof(text) - n, " %u=%02X%02X%02X%02X", colors[i].id, colors[i].r, colors[i].g, colors[i].b, colors[i].a);
    Log(text);
    return Success;
}
