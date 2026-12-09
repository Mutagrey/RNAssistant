#define NOMINMAX
#include <windows.h>
#include <algorithm>
#include <string>
#include <msclr/marshal_cppstd.h>

using namespace System;
using namespace System::Collections::Generic;
using namespace System::IO;
using namespace System::Reflection;
using namespace msclr::interop;

// Export/assembly-loading shim only. Managed OfficeHosts owns all HWND/session policy.
public ref class ManagedPanelHost abstract sealed
{
private:
    static Object^ _host = nullptr;
    static String^ _rootPath = nullptr;
    static IntPtr _officeHwnd = IntPtr::Zero;
    static String^ _lastError = String::Empty;
    static Dictionary<String^, String^>^ _libraries = nullptr;

    static Object^ Invoke(String^ name, array<Object^>^ arguments)
    {
        try { return _host->GetType()->GetMethod(name)->Invoke(_host, arguments); }
        catch (TargetInvocationException^ ex) { throw ex->InnerException == nullptr ? ex : ex->InnerException; }
    }

    static void FollowSuccessor()
    {
        for (int i = 0; i < 4 && _host != nullptr; ++i)
        {
            Object^ next = _host->GetType()->GetProperty("Successor")->GetValue(_host, nullptr);
            if (next == nullptr) break;
            _host = next;
        }
    }

public:
    static int ShowPanel(IntPtr officeHwnd, String^ rootPath, int hostKind)
    {
        try
        {
            ValidateShowArguments(officeHwnd, rootPath, hostKind);
            rootPath = Path::GetFullPath(rootPath);
            ConfigureAssemblyResolution(rootPath);
            FollowSuccessor();
            bool alive = _host != nullptr && !safe_cast<bool>(_host->GetType()->GetProperty("IsDisposed")->GetValue(_host, nullptr));
            array<Object^>^ arguments = gcnew array<Object^>(3);
            arguments[0] = hostKind; arguments[1] = officeHwnd.ToInt64(); arguments[2] = rootPath;
            if (!alive)
            {
                Type^ type = LoadPublishedAssembly(_libraries["RNAssistant.OfficeHosts.dll"])
                    ->GetType("RNAssistant.OfficeHosts.Windows.InProcessWindowHost", true);
                _host = type->GetMethod("Create", BindingFlags::Public | BindingFlags::Static)->Invoke(nullptr, arguments);
            }
            else
            {
                // The managed owner validates the profile before resuming or switching documents.
                Invoke("Show", arguments);
            }
            _officeHwnd = officeHwnd;
            Log("Panel open request accepted.");
            ClearError(); return 0;
        }
        catch (Exception^ ex) { return Fail(-1, "Could not show RN Assistant panel.", ex, officeHwnd); }
    }
    static int ClosePanel()
    {
        try
        {
            FollowSuccessor();
            if (_host != nullptr) Invoke("Shutdown", nullptr);
            _host = nullptr; ClearError(); return 0;
        }
        catch (Exception^ ex) { return Fail(-1, "Could not close RN Assistant panel.", ex, _officeHwnd); }
    }
    static int SetVisible(bool visible)
    {
        try
        {
            FollowSuccessor();
            if (_host == nullptr || safe_cast<bool>(_host->GetType()->GetProperty("IsDisposed")->GetValue(_host, nullptr)))
            { SetError("Panel has not been created."); return -3; }
            array<Object^>^ arguments = gcnew array<Object^>(1); arguments[0] = visible;
            Invoke("SetVisible", arguments);
            ClearError(); return 0;
        }
        catch (Exception^ ex) { return Fail(-1, "Could not change panel visibility.", ex, _officeHwnd); }
    }
    static String^ LastError() { return _lastError == nullptr ? String::Empty : _lastError; }
private:
    static void ValidateShowArguments(IntPtr officeHwnd, String^ rootPath, int hostKind)
    {
        HWND hwnd = static_cast<HWND>(officeHwnd.ToPointer());
        if (hwnd == nullptr || !IsWindow(hwnd))
        {
            throw gcnew ArgumentException("Office HWND is invalid.");
        }

        if (IsIconic(hwnd))
        {
            throw gcnew InvalidOperationException("Office window is minimized. Restore it before showing the panel.");
        }

        if (String::IsNullOrWhiteSpace(rootPath))
        {
            throw gcnew ArgumentException("Portable root path is empty.");
        }

        if (!Directory::Exists(rootPath))
        {
            throw gcnew DirectoryNotFoundException("Portable root path was not found: " + rootPath);
        }

        if (hostKind < 1 || hostKind > 4)
        {
            throw gcnew ArgumentOutOfRangeException("hostKind", "Host kind must be 1..4.");
        }
    }

    static void ConfigureAssemblyResolution(String^ rootPath)
    {
        array<Char>^ separators = gcnew array<Char>(2);
        separators[0] = Path::DirectorySeparatorChar;
        separators[1] = Path::AltDirectorySeparatorChar;
        if (_libraries != nullptr)
        {
            if (!String::Equals(_rootPath->TrimEnd(separators), rootPath->TrimEnd(separators), StringComparison::OrdinalIgnoreCase))
                throw gcnew InvalidOperationException("Restart Office to use another RNAssistant portable root; loaded assemblies cannot be replaced in this process.");
            return;
        }
        String^ lib = Path::Combine(rootPath, "lib");
        auto libraries = gcnew Dictionary<String^, String^>(StringComparer::OrdinalIgnoreCase);
        for each (String^ entry in File::ReadAllLines(Path::Combine(rootPath, ".rnassistant-portable-files")))
        {
            if (!String::Equals(Path::GetDirectoryName(entry), "lib", StringComparison::OrdinalIgnoreCase) ||
                !entry->EndsWith(".dll", StringComparison::OrdinalIgnoreCase)) continue;
            String^ file = Path::GetFileName(entry);
            libraries->Add(file, Path::Combine(lib, file));
        }
        if (!libraries->ContainsKey("RNAssistant.OfficeHosts.dll"))
            throw gcnew InvalidDataException("Portable manifest is missing RNAssistant.OfficeHosts.dll.");
        _rootPath = rootPath;
        _libraries = libraries;
        AppDomain::CurrentDomain->AssemblyResolve +=
            gcnew ResolveEventHandler(&ManagedPanelHost::ResolveAssembly);
    }

    static Assembly^ LoadPublishedAssembly(String^ path)
    {
        Assembly^ assembly = Assembly::LoadFrom(path);
        if (!String::Equals(assembly->Location, path, StringComparison::OrdinalIgnoreCase))
            throw gcnew FileLoadException("Office already loaded this assembly from another folder: " + assembly->Location, path);
        return assembly;
    }

    static Assembly^ ResolveAssembly(Object^, ResolveEventArgs^ args)
    {
        try
        {
            Assembly^ owner = args->RequestingAssembly;
            if (owner == nullptr || owner->IsDynamic || String::IsNullOrEmpty(owner->Location)) return nullptr;
            String^ ownerPath;
            if (!_libraries->TryGetValue(Path::GetFileName(owner->Location), ownerPath) ||
                !String::Equals(owner->Location, ownerPath, StringComparison::OrdinalIgnoreCase)) return nullptr;

            AssemblyName^ requested = gcnew AssemblyName(args->Name);
            String^ candidate;
            if (!_libraries->TryGetValue(requested->Name + ".dll", candidate)) return nullptr;
            AssemblyName^ published = AssemblyName::GetAssemblyName(candidate);
            // The portable package pins one version for transitive references to older dependencies.
            if (requested->Version != nullptr && requested->Version->CompareTo(published->Version) > 0) return nullptr;
            requested->Version = published->Version;
            if (!String::Equals(requested->FullName, published->FullName, StringComparison::OrdinalIgnoreCase)) return nullptr;
            return LoadPublishedAssembly(candidate);
        }
        catch (Exception^ ex)
        {
            SetError("Managed assembly resolution failed: " + ex);
            return nullptr;
        }
    }

    static int Fail(int result, String^ message, Exception^ exception, IntPtr owner)
    {
        String^ detail = message + Environment::NewLine + exception;
        SetError(detail);
        Log("ERROR: " + detail);
        HWND hwnd = static_cast<HWND>(owner.ToPointer());
        MessageBoxW(hwnd, marshal_as<std::wstring>(detail).c_str(), L"RN Assistant", MB_OK | MB_ICONERROR);
        return result;
    }

    static void Log(String^ message)
    {
        if (String::IsNullOrWhiteSpace(_rootPath))
        {
            return;
        }

        try
        {
            String^ logDirectory = Path::Combine(_rootPath, "logs");
            Directory::CreateDirectory(logDirectory);
            String^ line = DateTime::Now.ToString("yyyy-MM-dd HH:mm:ss.fff")
                + " [NATIVE] " + message + Environment::NewLine;
            File::AppendAllText(Path::Combine(logDirectory, "native-host.log"), line);
        }
        catch (Exception^)
        {
        }
    }

    static void SetError(String^ message)
    {
        _lastError = message == nullptr ? String::Empty : message;
    }

    static void ClearError()
    {
        _lastError = String::Empty;
    }
};

extern "C" __declspec(dllexport)
int __stdcall Host_ShowPanelEx(HWND officeHwnd, const wchar_t* rootPath, int hostKind)
{
    try
    {
        String^ managedRoot = gcnew String(rootPath == nullptr ? L"" : rootPath);
        return ManagedPanelHost::ShowPanel(IntPtr(officeHwnd), managedRoot, hostKind);
    }
    catch (Exception^ ex)
    {
        MessageBoxW(officeHwnd, marshal_as<std::wstring>(ex->ToString()).c_str(), L"RN Assistant native host", MB_OK | MB_ICONERROR);
        return -1;
    }
    catch (...)
    {
        MessageBoxW(officeHwnd, L"Unknown native exception.", L"RN Assistant native host", MB_OK | MB_ICONERROR);
        return -2;
    }
}

extern "C" __declspec(dllexport)
int __stdcall Host_ShowPanel(HWND officeHwnd, const wchar_t* rootPath)
{
    return Host_ShowPanelEx(officeHwnd, rootPath, 1);
}

extern "C" __declspec(dllexport)
int __stdcall Host_ClosePanel()
{
    return ManagedPanelHost::ClosePanel();
}

extern "C" __declspec(dllexport)
int __stdcall Host_SetPanelVisible(int visible)
{
    return ManagedPanelHost::SetVisible(visible != 0);
}

extern "C" __declspec(dllexport)
int __stdcall Host_GetLastErrorMessage(wchar_t* buffer, int bufferChars)
{
    try
    {
        std::wstring message = marshal_as<std::wstring>(ManagedPanelHost::LastError());
        int required = static_cast<int>(message.length()) + 1;
        if (buffer == nullptr || bufferChars <= 0)
        {
            return required;
        }

        int count = std::min(static_cast<int>(message.length()), bufferChars - 1);
        if (count > 0)
        {
            wmemcpy_s(buffer, bufferChars, message.c_str(), count);
        }
        buffer[count] = L'\0';
        return count;
    }
    catch (...)
    {
        return -2;
    }
}
