#define UNICODE
#include <windows.h>
#include <shobjidl.h>
#include <shlobj.h>
#include <wrl.h>
#include <cstdio>
using Microsoft::WRL::ComPtr;
int wmain(int argc,wchar_t** argv){
    if(argc!=4)return 1;
    if(FAILED(CoInitializeEx(nullptr,COINIT_APARTMENTTHREADED)))return 2;
    GUID id;CLSIDFromString(L"{984AF91E-1632-480C-92EE-35FD15A04A11}",&id);
    ComPtr<IClassFactory> cf;
    bool installed=wcscmp(argv[1],L"--installed")==0;
    if(installed){
        auto hr=CoGetClassObject(id,CLSCTX_LOCAL_SERVER,nullptr,IID_PPV_ARGS(&cf));
        if(FAILED(hr)){printf("COM activation %08lx\n",hr);return 5;}
    }else{
        HMODULE dll=LoadLibraryW(argv[1]);if(!dll)return 3;
        auto factory=(decltype(&DllGetClassObject))GetProcAddress(dll,"DllGetClassObject");
        if(!factory)return 4;
        if(FAILED(factory(id,IID_PPV_ARGS(&cf))))return 5;
    }
    ComPtr<IExplorerCommand> command;
    if(FAILED(cf->CreateInstance(nullptr,IID_PPV_ARGS(&command))))return 6;
    PIDLIST_ABSOLUTE a=ILCreateFromPathW(argv[2]),b=ILCreateFromPathW(argv[3]);
    if(!a||!b)return 7;
    PCIDLIST_ABSOLUTE paths[]={a,b};
    for(int i=0;i<3;i++){
        ComPtr<IShellItemArray> selected;
        if(FAILED(SHCreateShellItemArrayFromIDLists(i==2?2:1,paths+(i==1),&selected)))return 8;
        EXPCMDSTATE state;
        if(FAILED(command->GetState(selected.Get(),TRUE,&state))||state!=(i==0?ECS_ENABLED:ECS_HIDDEN))return 9;
    }
    ComPtr<IEnumExplorerCommand> items;
    if(FAILED(command->EnumSubCommands(&items)))return 10;
    int count=0;
    ComPtr<IExplorerCommand> verb;
    while(items->Next(1,verb.ReleaseAndGetAddressOf(),nullptr)==S_OK){
        LPWSTR name=nullptr;
        if(FAILED(verb->GetTitle(nullptr,&name))||!name)return 11;
        CoTaskMemFree(name);count++;
        if(installed&&(count==6||count==8)){
            ComPtr<IShellItemArray> selected;
            if(FAILED(SHCreateShellItemArrayFromIDLists(1,paths,&selected)))return 13;
            auto hr=verb->Invoke(selected.Get(),nullptr);
            if(FAILED(hr)){printf("Invoke %08lx\n",hr);return 14;}
        }
    }
    printf("Single video enabled, non-video and multiple hidden. Verbs: %d\n",count);
    ILFree(a);ILFree(b);
    return count==8?0:12;
}
