#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <ole2.h>
#include <shellapi.h>
#include <shlobj.h>
#include <strsafe.h>
#include <cwchar>
#include <new>
#include <string>

namespace
{
    constexpr CLSID HandlerId = {0x6401a1f1, 0x7d24, 0x4ff4, {0xab, 0x30, 0x92, 0xca, 0xd7, 0x4d, 0xf0, 0xa5}};
    constexpr wchar_t ServerKey[] =
        L"Software\\Classes\\CLSID\\{6401A1F1-7D24-4FF4-AB30-92CAD74DF0A5}\\InprocServer32";
    constexpr DWORD MaxRequestBytes = 4 * 1024 * 1024;
    // Explorer's file drop menu uses 1 for its Copy action. Leave other defaults to the Shell.
    constexpr UINT ShellCopyCommand = 1;
    volatile LONG ObjectCount = 0;

    struct ClipboardMedium
    {
        STGMEDIUM value{};
        ~ClipboardMedium() { if (value.tymed != TYMED_NULL) ReleaseStgMedium(&value); }

        bool Read(IDataObject* data, CLIPFORMAT id)
        {
            FORMATETC format = {id, nullptr, DVASPECT_CONTENT, -1, TYMED_HGLOBAL};
            return id && SUCCEEDED(data->GetData(&format, &value)) && value.tymed == TYMED_HGLOBAL && value.hGlobal;
        }
    };

    DWORD ReadEffect(IDataObject* data, const wchar_t* name)
    {
        ClipboardMedium medium;
        if (!medium.Read(data, static_cast<CLIPFORMAT>(RegisterClipboardFormatW(name))))
            return 0;

        const auto value = static_cast<const DWORD*>(GlobalLock(medium.value.hGlobal));
        if (!value) return 0;
        const DWORD result = GlobalSize(medium.value.hGlobal) >= sizeof(DWORD) ? *value : 0;
        GlobalUnlock(medium.value.hGlobal);
        return result;
    }

    bool IsClipboardObject(IDataObject* data)
    {
        if (OleIsCurrentClipboard(data) == S_OK) return true;

        IDataObject* clipboard = nullptr;
        if (FAILED(OleGetClipboard(&clipboard)) || !clipboard) return false;

        IUnknown* sourceIdentity = nullptr;
        IUnknown* clipboardIdentity = nullptr;
        data->QueryInterface(IID_IUnknown, reinterpret_cast<void**>(&sourceIdentity));
        clipboard->QueryInterface(IID_IUnknown, reinterpret_cast<void**>(&clipboardIdentity));
        const bool same = sourceIdentity && sourceIdentity == clipboardIdentity;
        if (sourceIdentity) sourceIdentity->Release();
        if (clipboardIdentity) clipboardIdentity->Release();
        clipboard->Release();
        return same;
    }

    bool IsExplorer()
    {
        wchar_t executable[MAX_PATH]{}, explorer[MAX_PATH]{};
        const DWORD length = GetWindowsDirectoryW(explorer, ARRAYSIZE(explorer));
        return length && length < ARRAYSIZE(explorer)
            && SUCCEEDED(StringCchCatW(explorer, ARRAYSIZE(explorer), L"\\explorer.exe"))
            && GetModuleFileNameW(nullptr, executable, ARRAYSIZE(executable)) < ARRAYSIZE(executable)
            && _wcsicmp(executable, explorer) == 0;
    }

    bool GetExecutable(wchar_t (&executable)[MAX_PATH])
    {
        DWORD size = sizeof(executable);
        return RegGetValueW(HKEY_CURRENT_USER, ServerKey, L"Executable", RRF_RT_REG_SZ, nullptr, executable, &size)
            == ERROR_SUCCESS && executable[0];
    }

    bool IsLocalPath(const wchar_t* path)
    {
        if (!path || !((path[0] >= L'A' && path[0] <= L'Z') || (path[0] >= L'a' && path[0] <= L'z'))
            || path[1] != L':' || path[2] != L'\\' || wcspbrk(path, L"\r\n"))
            return false;

        const wchar_t root[] = {path[0], L':', L'\\', L'\0'};
        const UINT type = GetDriveTypeW(root);
        return type == DRIVE_FIXED || type == DRIVE_REMOVABLE;
    }

    bool CanCopyTo(const std::wstring& source, const std::wstring& destination)
    {
        const auto separator = source.find_last_of(L'\\');
        if (separator == std::wstring::npos || separator == source.size() - 1)
            return false;

        const std::wstring name = source.substr(separator + 1);
        const std::wstring target = destination.back() == L'\\' ? destination + name : destination + L'\\' + name;
        return _wcsicmp(source.c_str(), target.c_str()) != 0
            && !(target.size() > source.size() && target[source.size()] == L'\\'
                && _wcsnicmp(source.c_str(), target.c_str(), source.size()) == 0);
    }

    bool ReadRequest(PCIDLIST_ABSOLUTE folder, IDataObject* data, std::wstring& request)
    {
        wchar_t executable[MAX_PATH]{};
        if (!folder || !data || !GetExecutable(executable))
            return false;

        const DWORD effect = ReadEffect(data, CFSTR_PREFERREDDROPEFFECT);
        if (!(effect & DROPEFFECT_COPY) || (effect & DROPEFFECT_MOVE) != 0
            || ReadEffect(data, CFSTR_INDRAGLOOP) || !IsClipboardObject(data))
            return false;

        PWSTR path = nullptr;
        if (FAILED(SHGetNameFromIDList(folder, SIGDN_FILESYSPATH, &path)) || !path)
            return false;

        const bool local = IsLocalPath(path);
        std::wstring destination;
        try
        {
            if (local) destination = path;
        }
        catch (...)
        {
            CoTaskMemFree(path);
            throw;
        }
        CoTaskMemFree(path);
        if (!local) return false;

        ClipboardMedium medium;
        if (!medium.Read(data, CF_HDROP)) return false;

        const auto drop = reinterpret_cast<HDROP>(medium.value.hGlobal);
        const UINT count = DragQueryFileW(drop, 0xffffffff, nullptr, 0);
        if (!count) return false;

        std::wstring content = L"\ufeffRobocopyGuiShellPaste/1\n" + destination + L'\n';
        for (UINT index = 0; index < count; ++index)
        {
            const UINT length = DragQueryFileW(drop, index, nullptr, 0);
            if (!length || length >= 32768
                || content.size() + length + 1 > MaxRequestBytes / sizeof(wchar_t))
                return false;

            std::wstring source(length + 1, L'\0');
            if (DragQueryFileW(drop, index, source.data(), length + 1) != length)
                return false;

            source.resize(length);
            if (!IsLocalPath(source.c_str()) || !CanCopyTo(source, destination))
                return false;

            content.append(source).push_back(L'\n');
        }

        request = std::move(content);
        return true;
    }

    HRESULT StartCopy(const wchar_t* executable, const std::wstring& request)
    {
        wchar_t temp[MAX_PATH], file[MAX_PATH];
        const DWORD size = GetTempPathW(ARRAYSIZE(temp), temp);
        if (!size || size >= ARRAYSIZE(temp)) return E_FAIL;

        GUID id;
        HRESULT status = CoCreateGuid(&id);
        if (FAILED(status)) return status;
        status = StringCchPrintfW(file, ARRAYSIZE(file),
            L"%sRobocopyGui-paste-%08lx%04x%04x%02x%02x%02x%02x%02x%02x%02x%02x.txt",
            temp, id.Data1, id.Data2, id.Data3, id.Data4[0], id.Data4[1], id.Data4[2], id.Data4[3],
            id.Data4[4], id.Data4[5], id.Data4[6], id.Data4[7]);
        if (FAILED(status)) return status;

        wchar_t command[3 * MAX_PATH];
        status = StringCchPrintfW(command, ARRAYSIZE(command), L"\"%s\" shell-paste --request \"%s\"", executable, file);
        if (FAILED(status)) return status;

        const HANDLE output = CreateFileW(file, GENERIC_WRITE, 0, nullptr, CREATE_NEW, FILE_ATTRIBUTE_TEMPORARY, nullptr);
        if (output == INVALID_HANDLE_VALUE) return HRESULT_FROM_WIN32(GetLastError());

        const auto bytes = static_cast<DWORD>(request.size() * sizeof(wchar_t));
        DWORD written = 0;
        const BOOL saved = WriteFile(output, request.data(), bytes, &written, nullptr);
        const auto writeError = saved ? ERROR_WRITE_FAULT : GetLastError();
        CloseHandle(output);
        if (!saved || written != bytes)
        {
            DeleteFileW(file);
            return HRESULT_FROM_WIN32(writeError);
        }

        STARTUPINFOW startup{};
        startup.cb = sizeof(startup);
        PROCESS_INFORMATION process{};
        if (!CreateProcessW(executable, command, nullptr, nullptr, FALSE, 0, nullptr, nullptr, &startup, &process))
        {
            const DWORD error = GetLastError();
            DeleteFileW(file);
            return HRESULT_FROM_WIN32(error);
        }

        CloseHandle(process.hThread);
        CloseHandle(process.hProcess);
        return S_OK;
    }

    class PasteHandler final : public IShellExtInit, public IContextMenu
    {
        volatile LONG references_ = 1;
        std::wstring request_;
        bool ownsCommand_ = false;

    public:
        PasteHandler() { InterlockedIncrement(&ObjectCount); }
        ~PasteHandler() { InterlockedDecrement(&ObjectCount); }

        STDMETHODIMP QueryInterface(REFIID iid, void** result) override
        {
            if (!result) return E_POINTER;
            *result = nullptr;
            if (iid == IID_IUnknown || iid == IID_IShellExtInit)
                *result = static_cast<IShellExtInit*>(this);
            else if (iid == IID_IContextMenu)
                *result = static_cast<IContextMenu*>(this);
            else
                return E_NOINTERFACE;
            AddRef();
            return S_OK;
        }

        STDMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&references_); }
        STDMETHODIMP_(ULONG) Release() override
        {
            const LONG references = InterlockedDecrement(&references_);
            if (!references) delete this;
            return references;
        }

        STDMETHODIMP Initialize(PCIDLIST_ABSOLUTE folder, IDataObject* data, HKEY) override
        {
            request_.clear();
            ownsCommand_ = false;
            try
            {
                return ReadRequest(folder, data, request_) ? S_OK : E_INVALIDARG;
            }
            catch (const std::bad_alloc&)
            {
                return E_OUTOFMEMORY;
            }
        }

        STDMETHODIMP QueryContextMenu(HMENU menu, UINT position, UINT first, UINT last, UINT flags) override
        {
            ownsCommand_ = false;
            wchar_t executable[MAX_PATH]{};
            if (request_.empty() || first > last || (flags & (CMF_DEFAULTONLY | CMF_NODEFAULT))
                || GetMenuDefaultItem(menu, FALSE, 0) != ShellCopyCommand || !GetExecutable(executable)
                || GetFileAttributesW(executable) == INVALID_FILE_ATTRIBUTES)
                return S_OK;

            if (!InsertMenuW(menu, position, MF_BYPOSITION | MF_STRING, first, L"Robocopy GUI"))
                return S_OK;
            if (!SetMenuDefaultItem(menu, first, FALSE))
            {
                DeleteMenu(menu, first, MF_BYCOMMAND);
                return S_OK;
            }

            ownsCommand_ = true;
            return MAKE_HRESULT(SEVERITY_SUCCESS, FACILITY_NULL, 1);
        }

        STDMETHODIMP InvokeCommand(CMINVOKECOMMANDINFO* command) override
        {
            if (!ownsCommand_ || !command || !IS_INTRESOURCE(command->lpVerb) || LOWORD(command->lpVerb) != 0)
                return E_INVALIDARG;

            wchar_t executable[MAX_PATH]{};
            if (!GetExecutable(executable)) return E_ABORT;

            return StartCopy(executable, request_);
        }

        STDMETHODIMP GetCommandString(UINT_PTR, UINT, UINT*, LPSTR, UINT) override { return E_NOTIMPL; }
    };

    class ClassFactory final : public IClassFactory
    {
        volatile LONG references_ = 1;

    public:
        ClassFactory() { InterlockedIncrement(&ObjectCount); }
        ~ClassFactory() { InterlockedDecrement(&ObjectCount); }

        STDMETHODIMP QueryInterface(REFIID iid, void** result) override
        {
            if (!result) return E_POINTER;
            *result = nullptr;
            if (iid != IID_IUnknown && iid != IID_IClassFactory) return E_NOINTERFACE;
            *result = static_cast<IClassFactory*>(this);
            AddRef();
            return S_OK;
        }

        STDMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&references_); }
        STDMETHODIMP_(ULONG) Release() override
        {
            const LONG references = InterlockedDecrement(&references_);
            if (!references) delete this;
            return references;
        }

        STDMETHODIMP CreateInstance(IUnknown* outer, REFIID iid, void** result) override
        {
            if (!result) return E_POINTER;
            *result = nullptr;
            if (outer) return CLASS_E_NOAGGREGATION;

            auto handler = new (std::nothrow) PasteHandler();
            if (!handler) return E_OUTOFMEMORY;
            const HRESULT status = handler->QueryInterface(iid, result);
            handler->Release();
            return status;
        }

        STDMETHODIMP LockServer(BOOL lock) override
        {
            if (lock) InterlockedIncrement(&ObjectCount);
            else InterlockedDecrement(&ObjectCount);
            return S_OK;
        }
    };
}

extern "C" __declspec(dllexport) HRESULT WINAPI DllCanUnloadNow()
{
    return InterlockedCompareExchange(&ObjectCount, 0, 0) == 0 ? S_OK : S_FALSE;
}

extern "C" __declspec(dllexport) HRESULT WINAPI DllGetClassObject(REFCLSID clsid, REFIID iid, void** result)
{
    if (!result) return E_POINTER;
    *result = nullptr;
    if (clsid != HandlerId || !IsExplorer()) return CLASS_E_CLASSNOTAVAILABLE;

    auto factory = new (std::nothrow) ClassFactory();
    if (!factory) return E_OUTOFMEMORY;
    const HRESULT status = factory->QueryInterface(iid, result);
    factory->Release();
    return status;
}
