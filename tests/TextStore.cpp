// Run the actual Windows TSF document and edit sessions in our own process.
// Only the application's plain-text buffer is a fixture. No TIP registration.
#include "../native/Transport.h"
#include <msctf.h>
#include <cstdio>
#include <cstdlib>
#include <string>

#define CHECK(test) do { if (!(test)) { std::fprintf(stderr, "Line %d: %s failed\n", __LINE__, #test); return 1; } } while (0)
#define OK(call) do { HRESULT hr = (call); if (FAILED(hr)) { std::fprintf(stderr, "Line %d: %s: 0x%08lx\n", __LINE__, #call, hr); return 1; } } while (0)

struct Store final : ITextStoreACP {
    LONG refs = 1;
    ITextStoreACPSink *sink = nullptr;
    TS_SELECTION_ACP selection{0, 0, {TS_AE_END, FALSE}};
    std::wstring text;
    STDMETHODIMP QueryInterface(REFIID iid, void **out) override {
        *out = nullptr;
        if (iid != IID_IUnknown && iid != __uuidof(ITextStoreACP)) return E_NOINTERFACE;
        *out = static_cast<ITextStoreACP *>(this);
        AddRef();
        return S_OK;
    }
    STDMETHODIMP_(ULONG) AddRef() override { return ++refs; }
    STDMETHODIMP_(ULONG) Release() override { return --refs; }
    STDMETHODIMP AdviseSink(REFIID iid, IUnknown *p, DWORD) override {
        if (sink) sink->Release();
        return p->QueryInterface(iid, reinterpret_cast<void **>(&sink));
    }
    STDMETHODIMP UnadviseSink(IUnknown *) override {
        if (sink) sink->Release();
        sink = nullptr;
        return S_OK;
    }
    STDMETHODIMP RequestLock(DWORD flags, HRESULT *result) override {
        if (!sink) return E_FAIL;
        *result = sink->OnLockGranted(flags);
        return S_OK;
    }
    STDMETHODIMP GetStatus(TS_STATUS *status) override { *status = {0, TS_SS_NOHIDDENTEXT}; return S_OK; }
    STDMETHODIMP QueryInsert(LONG a, LONG b, ULONG, LONG *start, LONG *end) override {
        *start = a; *end = b; return S_OK;
    }
    STDMETHODIMP GetSelection(ULONG, ULONG count, TS_SELECTION_ACP *sel, ULONG *got) override {
        *got = count ? 1 : 0;
        if (count) *sel = selection;
        return S_OK;
    }
    STDMETHODIMP SetSelection(ULONG count, const TS_SELECTION_ACP *sel) override {
        if (count) selection = *sel;
        return S_OK;
    }
    STDMETHODIMP GetText(LONG a, LONG b, WCHAR *buf, ULONG size, ULONG *read,
                         TS_RUNINFO *runs, ULONG count, ULONG *used, LONG *next) override {
        if (b < 0) b = LONG(text.size());
        if (a < 0 || a > b || b > LONG(text.size())) return E_INVALIDARG;
        ULONG length = b-a;
        if (size && length > size) length = size;
        if (size) text.copy(buf, length, a);
        if (read) *read = size ? length : 0;
        if (used) *used = count ? 1 : 0;
        if (count) runs[0] = {length, TS_RT_PLAIN};
        *next = a + length;
        return S_OK;
    }
    STDMETHODIMP SetText(DWORD, LONG a, LONG b, const WCHAR *buf, ULONG n, TS_TEXTCHANGE *change) override {
        if (a < 0 || a > b || b > LONG(text.size())) return E_INVALIDARG;
        text.replace(a, b-a, buf, n);
        if (change) *change = {a, b, a+LONG(n)};
        selection.acpStart = selection.acpEnd = a+n;
        return S_OK;
    }
    STDMETHODIMP InsertTextAtSelection(DWORD flags, const WCHAR *buf, ULONG n,
                                      LONG *a, LONG *b, TS_TEXTCHANGE *change) override {
        LONG start = selection.acpStart, end = selection.acpEnd;
        if (a) *a = start;
        if (b) *b = (flags & TS_IAS_QUERYONLY) ? end : start+LONG(n);
        if (flags & TS_IAS_QUERYONLY) return S_OK;
        return SetText(0, start, end, buf, n, change);
    }
    STDMETHODIMP GetFormattedText(LONG, LONG, IDataObject **) override { return E_NOTIMPL; }
    STDMETHODIMP GetEmbedded(LONG, REFGUID, REFIID, IUnknown **) override { return E_NOTIMPL; }
    STDMETHODIMP QueryInsertEmbedded(const GUID *, const FORMATETC *, BOOL *) override { return E_NOTIMPL; }
    STDMETHODIMP InsertEmbedded(DWORD, LONG, LONG, IDataObject *, TS_TEXTCHANGE *) override { return E_NOTIMPL; }
    STDMETHODIMP InsertEmbeddedAtSelection(DWORD, IDataObject *, LONG *, LONG *, TS_TEXTCHANGE *) override { return E_NOTIMPL; }
    STDMETHODIMP RequestSupportedAttrs(DWORD, ULONG, const TS_ATTRID *) override { return S_OK; }
    STDMETHODIMP RequestAttrsAtPosition(LONG, ULONG, const TS_ATTRID *, DWORD) override { return S_OK; }
    STDMETHODIMP RequestAttrsTransitioningAtPosition(LONG, ULONG, const TS_ATTRID *, DWORD) override { return S_OK; }
    STDMETHODIMP FindNextAttrTransition(LONG, LONG, ULONG, const TS_ATTRID *, DWORD, LONG *, BOOL *, LONG *) override { return E_NOTIMPL; }
    STDMETHODIMP RetrieveRequestedAttrs(ULONG, TS_ATTRVAL *, ULONG *got) override { *got = 0; return S_OK; }
    STDMETHODIMP GetEndACP(LONG *end) override { *end = LONG(text.size()); return S_OK; }
    STDMETHODIMP GetActiveView(TsViewCookie *view) override { *view = 1; return S_OK; }
    STDMETHODIMP GetACPFromPoint(TsViewCookie, const POINT *, DWORD, LONG *) override { return E_NOTIMPL; }
    STDMETHODIMP GetTextExt(TsViewCookie, LONG, LONG, RECT *rect, BOOL *clip) override {
        *rect = {90, 60, 91, 82}; *clip = FALSE; return S_OK;
    }
    STDMETHODIMP GetScreenExt(TsViewCookie, RECT *rect) override { *rect = {0,0,960,540}; return S_OK; }
    STDMETHODIMP GetWnd(TsViewCookie, HWND *wnd) override { *wnd = nullptr; return S_OK; }
};

bool ready() {
    for (int i = 0; i < 900 && !chumo::Available(); ++i) Sleep(50);
    return chumo::Available();
}

int main(int argc, char **argv) {
    CHECK(ready());
    if (argc == 2 && !strcmp(argv[1], "close")) {
        chumo::Reply reply;
        CHECK(chumo::Exchange(GetModuleHandleW(nullptr), nullptr, 258, {}, reply));
        return 0;
    }
    const GUID tip = {0x042f8bc1,0xb3b2,0x4994,{0x8f,0x22,0x9f,0xfb,0xa6,0x36,0xc2,0x87}};
    OK(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED));
    auto dll = LoadLibraryW(sizeof(void *) == 8 ? L"Chumo64.dll" : L"Chumo32.dll");
    CHECK(dll);
    auto factory = reinterpret_cast<decltype(&DllGetClassObject)>(GetProcAddress(dll, "DllGetClassObject"));
    auto canUnload = reinterpret_cast<decltype(&DllCanUnloadNow)>(GetProcAddress(dll, "DllCanUnloadNow"));
    CHECK(factory && canUnload && canUnload() == S_OK);
    IClassFactory *create;
    OK(factory(tip, IID_PPV_ARGS(&create)));
    ITfTextInputProcessor *ime;
    OK(create->CreateInstance(nullptr, IID_PPV_ARGS(&ime)));
    create->Release();
    ITfKeyEventSink *keys;
    OK(ime->QueryInterface(IID_PPV_ARGS(&keys)));
    ITfThreadMgr *mgr;
    OK(CoCreateInstance(CLSID_TF_ThreadMgr, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&mgr)));
    TfClientId app, client;
    OK(mgr->Activate(&app));
    ITfClientId *ids;
    OK(mgr->QueryInterface(IID_PPV_ARGS(&ids)));
    OK(ids->GetClientId(tip, &client));
    ids->Release();
    ITfDocumentMgr *doc;
    OK(mgr->CreateDocumentMgr(&doc));
    Store store;
    ITfContext *ctx;
    TfEditCookie edit;
    OK(doc->CreateContext(app, 0, &store, &ctx, &edit));
    OK(doc->Push(ctx));
    OK(mgr->SetFocus(doc));
    OK(ime->Activate(mgr, client));
    CHECK(canUnload() == S_FALSE);
    auto type = [&](const char *input) {
        for (; *input; ++input) {
            BOOL eat = FALSE;
            keys->OnTestKeyDown(ctx, *input, 0, &eat);
            if (!eat) { std::fprintf(stderr, "TestKeyDown %d\n", *input); return false; }
            keys->OnKeyDown(ctx, *input, 0, &eat);
            if (!eat) { std::fprintf(stderr, "KeyDown %d\n", *input); return false; }
        }
        return true;
    };
    CHECK(type("NIHAO"));
    CHECK(store.text == L"ni'hao");
    CHECK(type(" ") && store.text == L"你好");
    CHECK(type("\x22") && store.text == L"你好");
    CHECK(type("\x21") && store.text == L"你好");
    CHECK(type("3") && store.text == L"你好世界");
    BOOL eat = TRUE;
    OK(keys->OnTestKeyDown(ctx, VK_RETURN, 0, &eat));
    CHECK(!eat && store.text == L"你好世界");
    OK(keys->OnTestKeyDown(ctx, VK_SPACE, 0, &eat));
    CHECK(!eat);
    keys->OnSetFocus(FALSE);
    store.selection = {2, 4, {TS_AE_END, FALSE}};
    CHECK(type("SHURUFA") && store.text == L"你好世界");
    CHECK(type("1") && store.text == L"你好输入法");
    CHECK(type("ABC\r") && store.text == L"你好输入法abc");
    CHECK(type("NI"));
    keys->OnSetFocus(FALSE);
    CHECK(store.text == L"你好输入法abc");
    CHECK(type("JINTIANWANSHANGWOMENYIQIQUCHIFANBA"));
    CHECK(store.text.find(L"jin'tian'wan'shang") == 8 && store.text.find(L"…") == std::wstring::npos);
    CHECK(type("\b\x1b") && store.text == L"你好输入法abc");
    CHECK(type("VCS"));
    CHECK(type("\x22") && type("1"));
    CHECK(store.text.find(L"明天上午我们一起去图书馆") == 8);
    CHECK(store.text != L"你好输入法abc明天上午我们一起去图书馆学习吧");
    keys->OnSetFocus(FALSE);
    eat = TRUE;
    OK(keys->OnTestKeyDown(ctx, VK_SPACE, 0, &eat));
    CHECK(!eat);
    // In the fixture this spelling opens the actual settings/clipboard UI
    // and clicks Paste. Dispatch the normal callback in the client apartment.
    const auto original = store.text;
    CHECK(type("VCLIP"));
    MSG click{};
    CHECK(PeekMessageW(&click, nullptr, chumo::clickMessage, chumo::clickMessage, PM_REMOVE));
    DispatchMessageW(&click);
    CHECK(store.text == original + L"今天去图书馆");
    CHECK(type("NIHAP ") && store.text == original + L"今天去图书馆你好");
    CHECK(type("\x22") && type("1") && store.text == original + L"今天去图书馆你好请问");
    CHECK(type("ZOHNGGUO ") && store.text == original + L"今天去图书馆你好请问中国");
    keys->OnSetFocus(FALSE);
    for (int i = 0; i < 3; ++i) {
        CHECK(type("CHUMO4ZHOUBAO "));
        keys->OnSetFocus(FALSE);
    }
    const auto learned = store.text;
    CHECK(type("CHUMO  ") && store.text == learned + L"初墨周报");
    keys->OnSetFocus(FALSE);
    CHECK(type("CHUMOZHOUBAO ") && store.text == learned + L"初墨周报初墨周报");
    keys->OnSetFocus(FALSE);
    CHECK(!PeekMessageW(&click, nullptr, chumo::clickMessage, chumo::clickMessage, PM_REMOVE));
    if (argc == 3 && !strcmp(argv[1], "upgrade")) {
        // Keep the same apartment, input processor, document and focus. Only
        // the isolated renderer exits. The runner launches its replacement.
        chumo::Handle first{OpenProcess(SYNCHRONIZE, FALSE, strtoul(argv[2], nullptr, 10))};
        chumo::Reply reply;
        CHECK(first.value && chumo::Exchange(dll, nullptr, 258, {}, reply));
        CHECK(WaitForSingleObject(first.value, 10000) == WAIT_OBJECT_0);
        CHECK(ready());
        WCHAR path[MAX_PATH];
        auto n = GetFullPathNameW(sizeof(void *) == 8 ? L"..\\2.0.0\\Chumo64.dll" :
            L"..\\2.0.0\\Chumo32.dll", MAX_PATH, path, nullptr);
        CHECK(n && n < MAX_PATH);
        CHECK(SetEnvironmentVariableW(L"CHUMO_TEST_PREVIOUS", L""));
        CHECK(SetEnvironmentVariableW(L"CHUMO_TEST_CURRENT", L"C:\\unrelated\\2.0.0\\Chumo64.dll"));
        // This command always succeeds on the fixture. An unregistered peer
        // must never receive it even with the correct executable basename.
        CHECK(!chumo::Exchange(dll, nullptr, 258, {}, reply));
        CHECK(SetEnvironmentVariableW(L"CHUMO_TEST_PREVIOUS", path));
        const auto before = store.text;
        CHECK(type("VCS ") && store.text == before + L"升级成功");
        CHECK(SetEnvironmentVariableW(L"CHUMO_TEST_PREVIOUS", nullptr));
        CHECK(SetEnvironmentVariableW(L"CHUMO_TEST_CURRENT", path));
        CHECK(type("NIHAO 3") && store.text == before + L"升级成功你好世界");
        CHECK(canUnload() == S_FALSE);
        CHECK(chumo::Exchange(dll, nullptr, 258, {}, reply));
    }
    OK(ime->Deactivate());
    keys->Release();
    ime->Release();
    OK(mgr->SetFocus(nullptr));
    doc->Pop(TF_POPF_ALL);
    ctx->Release();
    doc->Release();
    mgr->Deactivate();
    mgr->Release();
    CHECK(canUnload() == S_OK);
    FreeLibrary(dll);
    CoUninitialize();
    std::printf("Windows TSF %u-bit document, composition, prediction, replacement and focus passed.\n",
        unsigned(sizeof(void *) * 8));
}
