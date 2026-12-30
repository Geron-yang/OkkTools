#define UNICODE
#define _UNICODE
#include <windows.h>
#include <shobjidl.h>
#include <shlwapi.h>
#include <wrl.h>
#include <string>
#include <algorithm>
#include <cwctype>
using namespace Microsoft::WRL;
using namespace Microsoft::WRL::Wrappers;
using std::wstring;
extern "C" IMAGE_DOS_HEADER __ImageBase;
static const GUID clsid={0x984af91e,0x1632,0x480c,{0x92,0xee,0x35,0xfd,0x15,0xa0,0x4a,0x11}};
static const wchar_t* captions[]={L"Okk Tools",L"在 Okk Tools 中打开",L"转换为 MP4",L"转换为 MKV",L"转换为 MOV",L"快速压缩",L"提取音频",L"提取字幕",L"提取序列帧"};
static const wchar_t* verbs[]={L"",L"open",L"mp4",L"mkv",L"mov",L"compress",L"audio",L"subtitle",L"frames"};
static wstring AppPath(){
    wchar_t buf[32768];
    DWORD len=GetModuleFileNameW((HMODULE)&__ImageBase,buf,32768);
    wstring path(buf,len);
    return path.substr(0,path.find_last_of(L'\\')+1)+L"OkkTools.exe";
}
static bool Video(IShellItemArray* selection,wstring& path){
    DWORD count=0;
    if(!selection||FAILED(selection->GetCount(&count))||count!=1)return false;
    ComPtr<IShellItem> item;
    if(FAILED(selection->GetItemAt(0,&item)))return false;
    SFGAOF attrs=0;
    if(FAILED(item->GetAttributes(SFGAO_FOLDER|SFGAO_FILESYSTEM,&attrs))||(attrs&SFGAO_FOLDER)||!(attrs&SFGAO_FILESYSTEM))return false;
    PWSTR raw=nullptr;
    if(FAILED(item->GetDisplayName(SIGDN_FILESYSPATH,&raw)))return false;
    path=raw;CoTaskMemFree(raw);
    if(path.size()<4||path[1]!=L':'||path.find(L'"')!=wstring::npos)return false;
    auto pos=path.find_last_of(L'.');
    if(pos==wstring::npos)return false;
    wstring ext=path.substr(pos);
    std::transform(ext.begin(),ext.end(),ext.begin(),[](wchar_t c){return (wchar_t)towlower(c);});
    const wstring allowed=L"|.mp4|.mkv|.mov|.webm|.avi|.m4v|.m4s|.flv|.ts|.mts|.m2ts|.wmv|.mpeg|.mpg|.3gp|.vob|.mxf|.ogv|.asf|";
    return allowed.find(L"|"+ext+L"|")!=wstring::npos;
}
template<class Interface>using Classic=RuntimeClass<RuntimeClassFlags<ClassicCom>,Interface>;
class Command final:public Classic<IExplorerCommand>{
    int index;
public:
    explicit Command(int i=0):index(i){}
    IFACEMETHODIMP GetTitle(IShellItemArray*,LPWSTR* text)override{return SHStrDupW(captions[index],text);}
    IFACEMETHODIMP GetIcon(IShellItemArray*,LPWSTR* text)override{return SHStrDupW((AppPath()+L",0").c_str(),text);}
    IFACEMETHODIMP GetToolTip(IShellItemArray*,LPWSTR* text)override{*text=nullptr;return E_NOTIMPL;}
    IFACEMETHODIMP GetCanonicalName(GUID* id)override{*id=clsid;id->Data1+=index;return S_OK;}
    IFACEMETHODIMP GetState(IShellItemArray* sel,BOOL,EXPCMDSTATE* state)override{
        wstring path;*state=Video(sel,path)?ECS_ENABLED:ECS_HIDDEN;return S_OK;
    }
    IFACEMETHODIMP Invoke(IShellItemArray* sel,IBindCtx*)override{
        wstring path;if(!index||!Video(sel,path))return E_INVALIDARG;
        wstring exe=AppPath(),cmd=L"\""+exe+L"\" --quick "+verbs[index]+L" \""+path+L"\"";
        STARTUPINFOW si={sizeof(si)};PROCESS_INFORMATION pi={};
        if(!CreateProcessW(exe.c_str(),cmd.data(),nullptr,nullptr,FALSE,0,nullptr,nullptr,&si,&pi))return HRESULT_FROM_WIN32(GetLastError());
        CloseHandle(pi.hThread);CloseHandle(pi.hProcess);return S_OK;
    }
    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* f)override{*f=index?ECF_DEFAULT:ECF_HASSUBCOMMANDS;return S_OK;}
    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** out)override;
};
class Commands final:public Classic<IEnumExplorerCommand>{
    unsigned pos=1;
public:
    IFACEMETHODIMP Next(ULONG count,IExplorerCommand** out,ULONG* fetched)override{
        if(!out||(!fetched&&count>1))return E_POINTER;
        ULONG n=0;
        while(n<count&&pos<_countof(verbs)){
            auto c=Make<Command>(int(pos++));if(!c)return E_OUTOFMEMORY;
            out[n++]=c.Detach();
        }
        if(fetched)*fetched=n;
        return n==count?S_OK:S_FALSE;
    }
    IFACEMETHODIMP Skip(ULONG count)override{auto n=min(count,(ULONG)(_countof(verbs)-pos));pos+=n;return n==count?S_OK:S_FALSE;}
    IFACEMETHODIMP Reset()override{pos=1;return S_OK;}
    IFACEMETHODIMP Clone(IEnumExplorerCommand** out)override{
        auto obj=Make<Commands>();if(!obj)return E_OUTOFMEMORY;obj->pos=pos;*out=obj.Detach();return S_OK;
    }
};
HRESULT Command::EnumSubCommands(IEnumExplorerCommand** out){
    *out=nullptr;if(index)return E_NOTIMPL;
    auto obj=Make<Commands>();if(!obj)return E_OUTOFMEMORY;*out=obj.Detach();return S_OK;
}
class Factory final:public Classic<IClassFactory>{
public:
    IFACEMETHODIMP CreateInstance(IUnknown* outer,REFIID id,void** out)override{
        *out=nullptr;if(outer)return CLASS_E_NOAGGREGATION;
        auto obj=Make<Command>();if(!obj)return E_OUTOFMEMORY;return obj.CopyTo(id,out);
    }
    IFACEMETHODIMP LockServer(BOOL lock)override{if(lock)Module<InProc>::GetModule().IncrementObjectCount();else Module<InProc>::GetModule().DecrementObjectCount();return S_OK;}
};
STDAPI DllGetClassObject(REFCLSID id,REFIID iid,void** out){
    *out=nullptr;if(id!=clsid)return CLASS_E_CLASSNOTAVAILABLE;
    auto f=Make<Factory>();if(!f)return E_OUTOFMEMORY;return f.CopyTo(iid,out);
}
STDAPI DllCanUnloadNow(){
    return Module<InProc>::GetModule().GetObjectCount()?S_FALSE:S_OK;
}
BOOL WINAPI DllMain(HINSTANCE,DWORD reason,LPVOID){
    if(reason==DLL_PROCESS_ATTACH)Module<InProc>::GetModule().Create();
    return TRUE;
}
