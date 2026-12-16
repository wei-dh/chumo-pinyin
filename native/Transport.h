#pragma once
#include <windows.h>
#include <strsafe.h>

// A single, bounded request to the Chumo renderer in this desktop session.
// The request contains an IME command and a caret position, never document text.
namespace chumo {
constexpr UINT clickMessage = WM_APP + 0x4b1;
constexpr int options = 256, poll = 257;
constexpr int spelling = 1, prediction = 2, panel = 4, consumed = 8, reading = 16;
// Only an active TSF composition can receive uncommitted text in a reply.
constexpr DWORD inlineRequest = 0x10000;
struct Request { DWORD magic, target, command; LONG x, y; };
struct Reply { DWORD flags, bytes; WCHAR text[4096]; };
static_assert(sizeof(Request) == 20, "IPC layout");

struct Handle {
    HANDLE value;
    ~Handle() { if (value && value != INVALID_HANDLE_VALUE) CloseHandle(value); }
};

inline bool Transfer(HANDLE pipe, bool writing, void *data, DWORD length) {
#ifdef CHUMO_TEST
    // The verification host also rasterizes and writes several PNGs during
    // one synchronous edit on the software-rendered Windows runner.
    constexpr DWORD timeout = 5000;
#else
    constexpr DWORD timeout = 450;
#endif
    Handle event{CreateEventW(nullptr, TRUE, FALSE, nullptr)};
    if (!event.value) return false;
    BYTE *cursor = static_cast<BYTE *>(data);
    while (length) {
        OVERLAPPED request{};
        request.hEvent = event.value;
        DWORD n = 0;
        ResetEvent(event.value);
        BOOL done = writing ? WriteFile(pipe, cursor, length, &n, &request)
                            : ReadFile(pipe, cursor, length, &n, &request);
        if (!done) {
            if (GetLastError() != ERROR_IO_PENDING) return false;
            if (WaitForSingleObject(event.value, timeout) != WAIT_OBJECT_0) {
                CancelIoEx(pipe, &request);
                GetOverlappedResult(pipe, &request, &n, TRUE);
                return false;
            }
            if (!GetOverlappedResult(pipe, &request, &n, FALSE)) return false;
        }
        if (n == 0 || n > length) return false;
        cursor += n;
        length -= n;
    }
    return true;
}

#define CHUMO_CLS_KEY L"SOFTWARE\\Classes\\CLSID\\{042f8bc1-b3b2-4994-8f22-9ffba636c287}"
constexpr WCHAR clsKey[] = CHUMO_CLS_KEY;
constexpr WCHAR serverKey[] = CHUMO_CLS_KEY L"\\InprocServer32";
#undef CHUMO_CLS_KEY
constexpr WCHAR previous[] = L"PreviousProcessor";

inline bool RegisteredProcessor(bool prior, WCHAR (&path)[MAX_PATH]) {
#ifdef CHUMO_TEST
    // Isolated .test pipe only. Never change the machine's COM registration.
    DWORD n = GetEnvironmentVariableW(prior ? L"CHUMO_TEST_PREVIOUS" : L"CHUMO_TEST_CURRENT", path, MAX_PATH);
    return n && n < MAX_PATH;
#else
    // Use the machine registration in this client's registry view, never
    // HKCR (which also sees user overrides) or a user-writable setting.
    DWORD bytes = sizeof(path);
    return RegGetValueW(HKEY_LOCAL_MACHINE, serverKey, prior ? previous : nullptr,
                        RRF_RT_REG_SZ, nullptr, path, &bytes) == ERROR_SUCCESS;
#endif
}

// Return the length of the installation root, including its final separator.
// Only a single numeric version directory may vary between the two binaries.
inline size_t RootLength(const WCHAR *path, const WCHAR *file) {
    const WCHAR *end = wcsrchr(path, L'\\');
    if (!end || _wcsicmp(end + 1, file)) return 0;
    const WCHAR *start = end;
    for (int i = 0; i < 3; ++i) {
        const WCHAR *part = start;
        while (start != path && start[-1] >= L'0' && start[-1] <= L'9') --start;
        if (start == path || start == part) return 0;
        if (i == 2) return start[-1] == L'\\' ? size_t(start - path) : 0;
        if (*--start != L'.') return 0;
    }
    return 0;
}

inline bool MatchesRegistration(const WCHAR *client, const WCHAR *image, bool prior) {
    const WCHAR *dll = sizeof(void *) == 8 ? L"Chumo64.dll" : L"Chumo32.dll";
    size_t root = RootLength(client, dll);
    if (!root || root != RootLength(image, L"Chumo.exe") || _wcsnicmp(client, image, root)) return false;
    WCHAR registered[MAX_PATH];
    if (!RegisteredProcessor(prior, registered) || RootLength(registered, dll) != root) return false;
    size_t directory = wcsrchr(image, L'\\') + 1 - image;
    return _wcsnicmp(registered, image, directory) == 0;
}

inline bool OurHost(HANDLE pipe, HMODULE module) {
    ULONG pid;
    if (!GetNamedPipeServerProcessId(pipe, &pid)) return false;
    Handle server{OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid)};
    WCHAR image[MAX_PATH], expected[MAX_PATH];
    DWORD length = MAX_PATH;
    if (!server.value || !QueryFullProcessImageNameW(server.value, 0, image, &length)) return false;
    DWORD n = GetModuleFileNameW(module, expected, MAX_PATH);
    if (!n || n >= MAX_PATH) return false;
    const WCHAR *end = wcsrchr(expected, L'\\');
    if (!end) return false;
    size_t directory = end + 1 - expected;
    if (!_wcsnicmp(expected, image, directory) && !_wcsicmp(image + directory, L"Chumo.exe")) return true;
    // A process may keep this DLL for days. Recheck the actual pipe peer
    // on each request, including during a switch or a failed update rollback.
    return MatchesRegistration(expected, image, false) || MatchesRegistration(expected, image, true);
}

inline bool PipeName(WCHAR (&name)[96]) {
    DWORD session;
    if (!ProcessIdToSessionId(GetCurrentProcessId(), &session)) return false;
    StringCchPrintfW(name, 96, L"\\\\.\\pipe\\ChumoPinyin.040.%lu", session);
#ifdef CHUMO_TEST
    StringCchCatW(name, 96, L".test");
#endif
    return true;
}

inline bool Available() {
    WCHAR name[96];
    return PipeName(name) && WaitNamedPipeW(name, 50);
}

inline bool Exchange(HMODULE module, HWND target, DWORD key, POINT caret, Reply &reply) {
    WCHAR name[96];
    if (!PipeName(name)) return false;
    auto connect = [&]() {
        return CreateFileW(name, GENERIC_READ | GENERIC_WRITE, 0, nullptr, OPEN_EXISTING,
            FILE_FLAG_OVERLAPPED | SECURITY_SQOS_PRESENT | SECURITY_ANONYMOUS, nullptr);
    };
    Handle pipe{connect()};
    if (pipe.value == INVALID_HANDLE_VALUE && GetLastError() == ERROR_PIPE_BUSY && WaitNamedPipeW(name, 60))
        pipe.value = connect();
    if (pipe.value == INVALID_HANDLE_VALUE || !OurHost(pipe.value, module)) return false;
    Request request{0x434d0400, HandleToULong(target), key, caret.x, caret.y};
    BYTE ack = 1;
    return Transfer(pipe.value, true, &request, sizeof(request))
        && Transfer(pipe.value, false, &reply, 8)
        && reply.bytes <= sizeof(reply.text) && !(reply.bytes & 1)
        && Transfer(pipe.value, false, reply.text, reply.bytes)
        && Transfer(pipe.value, true, &ack, 1);
}
}
