// Apartment-threaded Windows Text Services Framework input processor.
#include "Transport.h"
#include <msctf.h>
#include <initguid.h>
#include <inputscope.h>
#include <new>

namespace {
HINSTANCE module;
LONG objects;
constexpr GUID tip = {0x042f8bc1,0xb3b2,0x4994,{0x8f,0x22,0x9f,0xfb,0xa6,0x36,0xc2,0x87}};
constexpr GUID profile = {0xc1682561,0xee85,0x40e7,{0xbf,0xea,0x33,0xdd,0x93,0x31,0x19,0x3b}};
constexpr WCHAR className[] = L"Chumo.Tsf.042f8bc1";

template<class T> struct Ptr {
    T *p = nullptr;
    Ptr() = default;
    Ptr(const Ptr&) = delete;
    ~Ptr() { if (p) p->Release(); }
    T *operator->() const { return p; }
    bool from(IUnknown *parent) {
        return parent && SUCCEEDED(parent->QueryInterface(IID_PPV_ARGS(&p))) && p;
    }
};

bool compartment(ITfCompartmentMgr *mgr, REFGUID id) {
    Ptr<ITfCompartment> value;
    VARIANT v{};
    bool set = mgr && SUCCEEDED(mgr->GetCompartment(id, &value.p)) && value.p &&
        SUCCEEDED(value->GetValue(&v)) && v.vt == VT_I4 && v.lVal;
    VariantClear(&v);
    return set;
}

bool writable(ITfContext *ctx) {
    if (!ctx) return false;
    TF_STATUS status{};
    if (SUCCEEDED(ctx->GetStatus(&status)) && (status.dwDynamicFlags & TF_SD_READONLY)) return false;
    Ptr<ITfCompartmentMgr> mgr;
    if (mgr.from(ctx) && (compartment(mgr.p, GUID_COMPARTMENT_KEYBOARD_DISABLED) ||
        compartment(mgr.p, GUID_COMPARTMENT_EMPTYCONTEXT))) return false;
    HWND focus = GetFocus();
    WCHAR name[64]{};
    if (focus && GetClassNameW(focus, name, 64) && (!_wcsicmp(name, L"Edit") ||
        !_wcsnicmp(name, L"RichEdit", 8)) && (GetWindowLongW(focus, GWL_STYLE) & ES_PASSWORD))
        return false;
    return true;
}

bool privateInput(ITfContext *ctx, TfEditCookie cookie, ITfRange *range) {
    Ptr<ITfReadOnlyProperty> property;
    if (FAILED(ctx->GetAppProperty(GUID_PROP_INPUTSCOPE, &property.p)) || !property.p) return false;
    VARIANT value{};
    Ptr<ITfInputScope> scopes;
    bool restricted = false;
    if (SUCCEEDED(property->GetValue(cookie, range, &value)) && value.vt == VT_UNKNOWN &&
        scopes.from(value.punkVal)) {
        InputScope *items = nullptr;
        UINT count = 0;
        if (SUCCEEDED(scopes->GetInputScopes(&items, &count)) && items) {
            for (UINT i = 0; i < count; ++i) {
                auto s = items[i];
                if (s == IS_PASSWORD || s == IS_PRIVATE || s == IS_NUMERIC_PASSWORD ||
                    s == IS_NUMERIC_PIN || s == IS_ALPHANUMERIC_PIN || s == IS_ALPHANUMERIC_PIN_SET)
                    restricted = true;
            }
        }
        CoTaskMemFree(items);
    }
    VariantClear(&value);
    return restricted;
}

POINT position(ITfContext *ctx, TfEditCookie cookie, ITfRange *range) {
    Ptr<ITfContextView> view;
    RECT rect{};
    BOOL clipped;
    if (SUCCEEDED(ctx->GetActiveView(&view.p)) && view.p &&
        SUCCEEDED(view->GetTextExt(cookie, range, &rect, &clipped)) && rect.bottom > rect.top)
        return {rect.left, rect.bottom};
    GUITHREADINFO info{};
    info.cbSize = sizeof(info);
    if (GetGUIThreadInfo(GetCurrentThreadId(), &info) && info.hwndCaret) {
        POINT pt{info.rcCaret.left, info.rcCaret.bottom};
        if (ClientToScreen(info.hwndCaret, &pt)) return pt;
    }
    POINT pt{};
    GetCursorPos(&pt);
    return pt;
}

int command(WPARAM key, DWORD state) {
    auto held = [](int vk) { return (GetKeyState(vk) & 0x8000) != 0; };
    if (held(VK_MENU) || held(VK_LWIN) || held(VK_RWIN)) return 0;
    if (held(VK_CONTROL)) return key == VK_OEM_COMMA && !held(VK_SHIFT) ? chumo::options : 0;
    if (held(VK_SHIFT)) return key == '1' ? '!' : key == VK_OEM_2 ? '?' : key == VK_OEM_1 ? ':' : 0;
    if (GetKeyState(VK_CAPITAL) & 1) return 0;
    if (key >= 'A' && key <= 'Z') return int(key - 'A' + 'a');
    if (key == VK_OEM_COMMA) return ',';
    if (key == VK_OEM_PERIOD) return '.';
    if (key == VK_OEM_1) return ';';
    if (!state) return 0;
    // Some applications suppress Enter as soon as TestKeyDown claims it,
    // even when OnKeyDown later declines it. Only typed pinyin uses Enter.
    if (key == VK_RETURN && !(state & chumo::spelling)) return 0;
    if (key >= VK_NUMPAD1 && key <= VK_NUMPAD5) return int(key - VK_NUMPAD1 + '1');
    if (key == VK_OEM_7) return '\'';
    if (key == VK_OEM_PLUS || key == VK_NEXT) return '=';
    if (key == VK_OEM_MINUS || key == VK_PRIOR) return '-';
    if ((key >= '1' && key <= '5') || key == VK_BACK || key == VK_ESCAPE ||
        key == VK_RETURN || key == VK_SPACE) return int(key);
    return 0;
}

class Service final : public ITfTextInputProcessor, public ITfKeyEventSink,
                      public ITfThreadMgrEventSink, public ITfEditSession, public ITfCompositionSink {
    LONG refs = 1;
    ITfThreadMgr *manager = nullptr;
    TfClientId id = 0;
    DWORD sink = TF_INVALID_COOKIE, state = 0;
    HWND target = nullptr;
    ITfContext *editing = nullptr;
    ITfComposition *composition = nullptr;
    int key = 0;
    BOOL used = FALSE;

    void dismiss() {
        if (target && state) {
            chumo::Reply reply;
            chumo::Exchange(module, target, 0, {}, reply);
        }
        state = 0;
    }

    void end(TfEditCookie cookie) {
        Ptr<ITfComposition> active;
        active.p = composition;
        composition = nullptr;
        if (active.p) active->EndComposition(cookie);
    }

    void cancel(TfEditCookie cookie) {
        Ptr<ITfRange> range;
        if (composition && SUCCEEDED(composition->GetRange(&range.p)) && range.p)
            range->SetText(cookie, 0, L"", 0);
        end(cookie);
    }

    void reset() {
        dismiss();
        if (!composition || editing) return;
        // Cancel only in the owning context, never in the newly focused app.
        Ptr<ITfRange> range;
        Ptr<ITfContext> ctx;
        if (SUCCEEDED(composition->GetRange(&range.p)) && range.p &&
            SUCCEEDED(range->GetContext(&ctx.p)) && ctx.p) {
            editing = ctx.p;
            key = 0;
            HRESULT result = E_FAIL;
            ctx->RequestEditSession(id, this, TF_ES_SYNC | TF_ES_READWRITE, &result);
            editing = nullptr;
        }
        if (composition) {
            Ptr<ITfComposition> abandoned;
            abandoned.p = composition;
            composition = nullptr;
        }
    }

    BOOL process(ITfContext *ctx, int cmd) {
        if (editing || !target || !cmd || !writable(ctx)) return FALSE;
        // Only synchronous edits are allowed. Never queue deferred insertion.
        editing = ctx;
        key = cmd;
        used = FALSE;
        HRESULT result = E_FAIL;
        HRESULT hr = ctx->RequestEditSession(id, this, TF_ES_SYNC | TF_ES_READWRITE, &result);
        editing = nullptr;
        if (hr != S_OK || result != S_OK) { reset(); return FALSE; }
        return used;
    }

    static LRESULT CALLBACK windowProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
        if (msg == chumo::clickMessage) {
            auto self = reinterpret_cast<Service *>(GetWindowLongPtrW(hwnd, GWLP_USERDATA));
            if (!self || !self->manager || !self->state) return 0;
            self->AddRef();
            Ptr<ITfDocumentMgr> doc;
            Ptr<ITfContext> ctx;
            if (SUCCEEDED(self->manager->GetFocus(&doc.p)) && doc.p &&
                SUCCEEDED(doc->GetTop(&ctx.p)) && ctx.p) self->process(ctx.p, chumo::poll);
            self->Release();
            return 0;
        }
        return DefWindowProcW(hwnd, msg, wp, lp);
    }
public:
    Service() { InterlockedIncrement(&objects); }
    ~Service() { InterlockedDecrement(&objects); }
    STDMETHODIMP QueryInterface(REFIID iid, void **out) override {
        if (!out) return E_POINTER;
        *out = nullptr;
        if (iid == IID_IUnknown || iid == __uuidof(ITfTextInputProcessor))
            *out = static_cast<ITfTextInputProcessor *>(this);
        else if (iid == __uuidof(ITfKeyEventSink)) *out = static_cast<ITfKeyEventSink *>(this);
        else if (iid == __uuidof(ITfThreadMgrEventSink)) *out = static_cast<ITfThreadMgrEventSink *>(this);
        else if (iid == __uuidof(ITfEditSession)) *out = static_cast<ITfEditSession *>(this);
        else if (iid == __uuidof(ITfCompositionSink)) *out = static_cast<ITfCompositionSink *>(this);
        else return E_NOINTERFACE;
        AddRef();
        return S_OK;
    }
    STDMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&refs); }
    STDMETHODIMP_(ULONG) Release() override {
        auto count = InterlockedDecrement(&refs);
        if (!count) delete this;
        return count;
    }
    STDMETHODIMP Activate(ITfThreadMgr *mgr, TfClientId tid) override {
        if (!mgr || manager) return E_UNEXPECTED;
        Ptr<ITfThreadMgrEx> ex;
        DWORD flags = 0;
        if (ex.from(mgr) && SUCCEEDED(ex->GetActiveFlags(&flags)) &&
            (flags & TF_TMF_SECUREMODE)) return E_ACCESSDENIED;
        WNDCLASSW wc{};
        wc.hInstance = module;
        wc.lpszClassName = className;
        wc.lpfnWndProc = windowProc;
        if (!RegisterClassW(&wc) && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) return HRESULT_FROM_WIN32(GetLastError());
        target = CreateWindowExW(0, className, nullptr, 0, 0, 0, 0, 0, HWND_MESSAGE, nullptr, module, nullptr);
        if (!target) return HRESULT_FROM_WIN32(GetLastError());
        SetWindowLongPtrW(target, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(this));
        manager = mgr;
        manager->AddRef();
        id = tid;
        Ptr<ITfSource> source;
        Ptr<ITfKeystrokeMgr> keys;
        HRESULT hr = E_NOINTERFACE;
        if (source.from(mgr) && keys.from(mgr)) {
            hr = source->AdviseSink(__uuidof(ITfThreadMgrEventSink),
                static_cast<ITfThreadMgrEventSink *>(this), &sink);
#ifndef CHUMO_TEST
            // The isolated test client is not a registered foreground TIP.
            // Its application calls the sink directly for each test key.
            if (SUCCEEDED(hr)) hr = keys->AdviseKeyEventSink(id, this, TRUE);
#endif
        }
        if (FAILED(hr)) Deactivate();
        return hr;
    }
    STDMETHODIMP Deactivate() override {
        reset();
#ifndef CHUMO_TEST
        Ptr<ITfKeystrokeMgr> keys;
        if (keys.from(manager)) keys->UnadviseKeyEventSink(id);
#endif
        Ptr<ITfSource> source;
        if (sink != TF_INVALID_COOKIE && source.from(manager)) source->UnadviseSink(sink);
        sink = TF_INVALID_COOKIE;
        if (target) { DestroyWindow(target); target = nullptr; }
        if (manager) { manager->Release(); manager = nullptr; }
        return S_OK;
    }

    STDMETHODIMP OnCompositionTerminated(TfEditCookie, ITfComposition *terminated) override {
        if (composition && composition == terminated) {
            composition = nullptr;
            terminated->Release();
            dismiss();
        }
        return S_OK;
    }
    STDMETHODIMP DoEditSession(TfEditCookie cookie) override {
        if (!editing) return E_UNEXPECTED;
        if (!key) { cancel(cookie); return S_OK; }
        TF_SELECTION sel{};
        ULONG got = 0;
        Ptr<ITfRange> range;
        if (FAILED(editing->GetSelection(cookie, TF_DEFAULT_SELECTION, 1, &sel, &got)) ||
            !got || !sel.range) return E_FAIL;
        range.p = sel.range;
        if (privateInput(editing, cookie, range.p)) return E_ACCESSDENIED;
        BOOL empty = FALSE;
        if (FAILED(range->IsEmpty(cookie, &empty))) return E_FAIL;
        POINT caret{};
        if (composition) {
            Ptr<ITfRange> active;
            LONG offset = 0;
            if (FAILED(composition->GetRange(&active.p)) || !active.p ||
                FAILED(range->CompareStart(cookie, active.p, TF_ANCHOR_END, &offset))) return E_FAIL;
            if (!empty || offset != 0) {
                // A mouse click moved the caret. Do not send a stale choice there.
                cancel(cookie);
                dismiss();
                editing->SetSelection(cookie, 1, &sel);
                if (key < 'a' || key > 'z') return S_OK;
            } else caret = position(editing, cookie, active.p);
        }
        // Never replace a selection with temporary text. Use a separate
        // reading popup until commit if inline composition is unavailable.
        if (!composition) {
            caret = position(editing, cookie, range.p);
            if (empty && key >= 'a' && key <= 'z' && !(state & chumo::spelling)) {
                Ptr<ITfContextComposition> owner;
                if (owner.from(editing))
                    owner->StartComposition(cookie, range.p, this, &composition);
            }
        }
        DWORD request = key | (composition ? chumo::inlineRequest : 0);
        chumo::Reply reply;
        if (!chumo::Exchange(module, target, request, caret, reply)) return E_FAIL;
        state = reply.flags & 7;
        used = (reply.flags & chumo::consumed) != 0;
        bool reading = (reply.flags & chumo::reading) != 0;
        if (reading && (!composition || !(state & chumo::spelling))) return E_FAIL;
        Ptr<ITfRange> result;
        if (composition) {
            if (FAILED(composition->GetRange(&result.p)) || !result.p ||
                FAILED(result->SetText(cookie, 0, reply.text, reply.bytes / sizeof(WCHAR)))) return E_FAIL;
            if (!reading) end(cookie);
        } else if (used && reply.bytes) {
            Ptr<ITfInsertAtSelection> insert;
            if (!insert.from(editing) || FAILED(insert->InsertTextAtSelection(cookie, 0,
                reply.text, reply.bytes / sizeof(WCHAR), &result.p))) return E_FAIL;
        }
        if (result.p && SUCCEEDED(result->Collapse(cookie, TF_ANCHOR_END))) {
            TF_SELECTION endSelection{result.p, {TF_AE_NONE, FALSE}};
            editing->SetSelection(cookie, 1, &endSelection);
        }
        return S_OK;
    }
    STDMETHODIMP OnTestKeyDown(ITfContext *ctx, WPARAM vk, LPARAM, BOOL *eat) override {
        *eat = command(vk, state) && writable(ctx) && chumo::Available();
        if (!*eat && vk != VK_CONTROL && vk != VK_SHIFT) reset();
        return S_OK;
    }
    STDMETHODIMP OnKeyDown(ITfContext *ctx, WPARAM vk, LPARAM, BOOL *eat) override {
        *eat = process(ctx, command(vk, state));
        return S_OK;
    }
    STDMETHODIMP OnTestKeyUp(ITfContext *, WPARAM, LPARAM, BOOL *eat) override { *eat = FALSE; return S_OK; }
    STDMETHODIMP OnKeyUp(ITfContext *, WPARAM, LPARAM, BOOL *eat) override { *eat = FALSE; return S_OK; }
    STDMETHODIMP OnPreservedKey(ITfContext *, REFGUID, BOOL *eat) override { *eat = FALSE; return S_OK; }
    STDMETHODIMP OnSetFocus(BOOL focus) override { if (!focus) reset(); return S_OK; }
    STDMETHODIMP OnSetFocus(ITfDocumentMgr *, ITfDocumentMgr *) override { reset(); return S_OK; }
    STDMETHODIMP OnInitDocumentMgr(ITfDocumentMgr *) override { return S_OK; }
    STDMETHODIMP OnUninitDocumentMgr(ITfDocumentMgr *) override { return S_OK; }
    STDMETHODIMP OnPushContext(ITfContext *) override { reset(); return S_OK; }
    STDMETHODIMP OnPopContext(ITfContext *) override { reset(); return S_OK; }
};

class Factory final : public IClassFactory {
    LONG refs = 1;
public:
    Factory() { InterlockedIncrement(&objects); }
    ~Factory() { InterlockedDecrement(&objects); }
    STDMETHODIMP QueryInterface(REFIID iid, void **out) override {
        if (!out) return E_POINTER;
        *out = nullptr;
        if (iid != IID_IUnknown && iid != IID_IClassFactory) return E_NOINTERFACE;
        *out = static_cast<IClassFactory *>(this);
        AddRef();
        return S_OK;
    }
    STDMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&refs); }
    STDMETHODIMP_(ULONG) Release() override {
        auto count = InterlockedDecrement(&refs);
        if (!count) delete this;
        return count;
    }
    STDMETHODIMP CreateInstance(IUnknown *outer, REFIID iid, void **out) override {
        if (outer) return CLASS_E_NOAGGREGATION;
        auto service = new(std::nothrow) Service;
        if (!service) return E_OUTOFMEMORY;
        HRESULT hr = service->QueryInterface(iid, out);
        service->Release();
        return hr;
    }
    STDMETHODIMP LockServer(BOOL lock) override {
        if (lock) InterlockedIncrement(&objects); else InterlockedDecrement(&objects);
        return S_OK;
    }
};

HRESULT profileRegistration(bool install) {
    Ptr<ITfInputProcessorProfiles> profiles;
    Ptr<ITfCategoryMgr> categories;
    HRESULT hr = CoCreateInstance(CLSID_TF_InputProcessorProfiles, nullptr, CLSCTX_INPROC_SERVER,
        IID_PPV_ARGS(&profiles.p));
    if (FAILED(hr)) return hr;
    hr = CoCreateInstance(CLSID_TF_CategoryMgr, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&categories.p));
    if (FAILED(hr)) return hr;
    if (!install) {
        profiles->EnableLanguageProfile(tip, 0x0804, profile, FALSE);
        profiles->RemoveLanguageProfile(tip, 0x0804, profile);
        profiles->Unregister(tip);
        categories->UnregisterCategory(tip, GUID_TFCAT_TIP_KEYBOARD, tip);
        LSTATUS error = RegDeleteTreeW(HKEY_LOCAL_MACHINE, chumo::clsKey);
        return error == ERROR_FILE_NOT_FOUND ? S_OK : HRESULT_FROM_WIN32(error);
    }
    WCHAR path[MAX_PATH]{};
    DWORD length = GetModuleFileNameW(module, path, MAX_PATH);
    if (!length || length >= MAX_PATH) return E_FAIL;
    HKEY root;
    LSTATUS error = RegCreateKeyExW(HKEY_LOCAL_MACHINE, chumo::clsKey, 0, nullptr, 0, KEY_WRITE, nullptr, &root, nullptr);
    if (error) return HRESULT_FROM_WIN32(error);
    constexpr WCHAR label[] = L"初墨拼音", threading[] = L"Apartment";
    error = RegSetKeyValueW(root, nullptr, nullptr, REG_SZ, label, sizeof(label));
    // Keep exactly one fallback for the service that is still running while
    // setup stages the new version. Re-registering must not erase it.
    WCHAR old[MAX_PATH];
    if (!error && chumo::RegisteredProcessor(false, old) && _wcsicmp(path, old))
        error = RegSetKeyValueW(root, L"InprocServer32", chumo::previous, REG_SZ,
                                old, DWORD((wcslen(old)+1)*sizeof(WCHAR)));
    if (!error) error = RegSetKeyValueW(root, L"InprocServer32", nullptr, REG_SZ, path, (length+1)*sizeof(WCHAR));
    if (!error) error = RegSetKeyValueW(root, L"InprocServer32", L"ThreadingModel", REG_SZ, threading, sizeof(threading));
    RegCloseKey(root);
    if (error) return HRESULT_FROM_WIN32(error);
    hr = profiles->Register(tip);
    if (SUCCEEDED(hr)) hr = profiles->AddLanguageProfile(tip, 0x0804, profile, label, ARRAYSIZE(label)-1, path, length, 0);
    if (SUCCEEDED(hr)) hr = categories->RegisterCategory(tip, GUID_TFCAT_TIP_KEYBOARD, tip);
    if (SUCCEEDED(hr)) hr = profiles->EnableLanguageProfile(tip, 0x0804, profile, TRUE);
    return hr;
}

HRESULT registration(bool install) {
    HRESULT co = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    if (FAILED(co) && co != RPC_E_CHANGED_MODE) return co;
    HRESULT result = profileRegistration(install);
    if (SUCCEEDED(co)) CoUninitialize();
    return result;
}
} // namespace

BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID) {
    if (reason == DLL_PROCESS_ATTACH) module = instance;
    return TRUE;
}
STDAPI DllCanUnloadNow() {
    if (InterlockedCompareExchange(&objects, 0, 0)) return S_FALSE;
    UnregisterClassW(className, module);
    return S_OK;
}
STDAPI DllGetClassObject(REFCLSID cls, REFIID iid, void **out) {
    if (cls != tip) return CLASS_E_CLASSNOTAVAILABLE;
    auto factory = new(std::nothrow) Factory;
    if (!factory) return E_OUTOFMEMORY;
    HRESULT hr = factory->QueryInterface(iid, out);
    factory->Release();
    return hr;
}
STDAPI DllRegisterServer() { return registration(true); }
STDAPI DllUnregisterServer() { return registration(false); }
