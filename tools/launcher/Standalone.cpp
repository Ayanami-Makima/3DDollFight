// Standalone entry point for the launcher. Unity owns its top-level HWND,
// mouse capture and message loop from the first frame to shutdown.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>

extern "C" {
    __declspec(dllexport) DWORD NvOptimusEnablement = 1;
    __declspec(dllexport) int AmdPowerXpressRequestHighPerformance = 1;
    __declspec(dllexport) extern const UINT D3D12SDKVersion = 618;
    __declspec(dllexport) const char* D3D12SDKPath = ".\\D3D12\\";
}

static HHOOK creating;

// Only the current thread in this process, only until our game window is
// created. An empty window region leaves the swap chain running at full
// resolution. The launcher removes it after the menu and curtain are ready.
static LRESULT CALLBACK OnCreate(int code, WPARAM arg, LPARAM data)
{
    if (code == HC_ACTION) {
        auto msg = reinterpret_cast<const CWPSTRUCT*>(data);
        if (msg->message == WM_CREATE) {
            wchar_t name[64] = {};
            GetClassNameW(msg->hwnd, name, ARRAYSIZE(name));
            if (lstrcmpW(name, L"UnityWndClass") == 0) {
                UnhookWindowsHookEx(creating);
                creating = nullptr;
                HRGN empty = CreateRectRgn(0, 0, 0, 0);
                if (empty && !SetWindowRgn(msg->hwnd, empty, FALSE)) DeleteObject(empty);
            }
        }
    }
    return CallNextHookEx(nullptr, code, arg, data);
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, LPWSTR options, int show)
{
    SetProcessDPIAware();
    wchar_t path[32768];
    DWORD length = GetModuleFileNameW(nullptr, path, ARRAYSIZE(path));
    if (!length || length >= ARRAYSIZE(path)) return ERROR_BAD_PATHNAME;
    while (length && path[length - 1] != L'\\') --length;
    constexpr wchar_t data[] = L"DollFight_Data";
    if (!length || length + ARRAYSIZE(data) > ARRAYSIZE(path)) return ERROR_BAD_PATHNAME;
    CopyMemory(path + length, data, sizeof(data));
    auto engine = LoadLibraryExW(L"UnityPlayer.dll", nullptr,
        LOAD_LIBRARY_SEARCH_APPLICATION_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!engine) return ERROR_MOD_NOT_FOUND;
    using Entry = int (WINAPI*)(HINSTANCE, LPCWSTR, LPWSTR, int);
    auto run = reinterpret_cast<Entry>(GetProcAddress(engine, "UnityMain2"));
    if (!run) return ERROR_PROC_NOT_FOUND;
    wchar_t ticket[33] = {};
    if (GetEnvironmentVariableW(L"DOLLFIGHT_START_TICKET", ticket, ARRAYSIZE(ticket)) == 32)
        creating = SetWindowsHookExW(WH_CALLWNDPROC, OnCreate, nullptr, GetCurrentThreadId());
    int result = run(instance, path, options, show);
    if (creating) UnhookWindowsHookEx(creating);
    return result;
}
