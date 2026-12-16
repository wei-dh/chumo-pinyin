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
            if (WaitForSingleObject(event.value, 450) != WAIT_OBJECT_0) {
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

inline bool OurHost(HANDLE pipe, HMODULE module) {
    ULONG pid;
    if (!GetNamedPipeServerProcessId(pipe, &pid)) return false;
    Handle server{OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid)};
    WCHAR image[MAX_PATH], expected[MAX_PATH];
    DWORD length = MAX_PATH;
    if (!server.value || !QueryFullProcessImageNameW(server.value, 0, image, &length)) return false;
    DWORD n = GetModuleFileNameW(module, expected, MAX_PATH);
    if (!n || n >= MAX_PATH) return false;
    WCHAR *end = wcsrchr(expected, L'\\');
    if (!end || FAILED(StringCchCopyW(end+1, MAX_PATH-(end+1-expected), L"Chumo.exe"))) return false;
    return _wcsicmp(expected, image) == 0;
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
