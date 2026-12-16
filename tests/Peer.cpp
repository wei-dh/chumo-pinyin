// Read-only production transport check. Load our installed component in a
// fresh test process and verify the live pipe peer without sending any keys.
#include "../native/Transport.h"
#include <cstdio>

#ifdef CHUMO_TEST
#error This check must use the machine registration and production pipe.
#endif

int wmain(int argc, WCHAR **argv) {
    WCHAR name[96];
    if (argc != 2 || !chumo::PipeName(name)) return 1;
    auto dll = LoadLibraryW(argv[1]);
    if (!dll) return 2;
    if (!WaitNamedPipeW(name, 2000)) return 3;
    chumo::Handle pipe{CreateFileW(name, GENERIC_READ | GENERIC_WRITE, 0, nullptr, OPEN_EXISTING,
        SECURITY_SQOS_PRESENT | SECURITY_ANONYMOUS, nullptr)};
    if (pipe.value == INVALID_HANDLE_VALUE || !chumo::OurHost(pipe.value, dll)) return 4;
    FreeLibrary(dll);
    std::printf("Verified installed %u-bit pipe peer.\n", unsigned(sizeof(void *) * 8));
    return 0;
}
