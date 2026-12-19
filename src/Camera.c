#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdint.h>
#include <string.h>
// Camera-only settings for the Steam 9573671 executable. Shake and FOV
// locations based on PlayDay's MIT-licensed PatchFix (see PatchFix-LICENSE.txt).
static wchar_t ini[MAX_PATH],logfile[MAX_PATH];
static void logline(const char *s){
    HANDLE f=CreateFileW(logfile, FILE_APPEND_DATA,FILE_SHARE_READ,NULL,OPEN_ALWAYS,FILE_ATTRIBUTE_NORMAL,NULL);
    if(f!=INVALID_HANDLE_VALUE){DWORD count;WriteFile(f,s,lstrlenA(s),&count,NULL);CloseHandle(f);}
}
static int option(const wchar_t* key,int def){return GetPrivateProfileIntW(L"Camera",key,def,ini);}
float scale=1.1f;
const float fminrad=0.017453293f,fmaxrad=2.7925268f;
#define STORE_FOV(name, reg) __attribute__((naked,noinline)) static void name(void){ \
    __asm__ volatile("lea -16(%esp),%esp\n movups %" reg ",(%esp)\n mulss _scale,%" reg "\n maxss _fminrad,%" reg "\n minss _fmaxrad,%" reg "\n movss %" reg ",160(%eax)\n movups (%esp),%" reg "\n lea 16(%esp),%esp\n ret");}
STORE_FOV(explore,"xmm1")
STORE_FOV(other,"xmm0")
typedef struct {DWORD va;int len; const char *before;BYTE after[8];int enable;} Edit;
static int change(BYTE *p, const void* data,int n){
    DWORD prot,old;
    if(!VirtualProtect(p,n,PAGE_EXECUTE_READWRITE,&prot))return 0;
    memcpy(p,data,n);
    FlushInstructionCache(GetCurrentProcess(),p,n);
    VirtualProtect(p,n,prot,&old);
    return 1;
}
static void install(void){
    BYTE *b=(BYTE*)GetModuleHandleW(NULL);
    DWORD len=GetModuleFileNameW(NULL,ini,MAX_PATH);
    if(!len || len>MAX_PATH-32)return;
    while(len && ini[len-1]!=L'\\')--len;
    ini[len]=0; lstrcpyW(logfile,ini);
    lstrcatW(logfile,L"TR2013-Camera\\Camera.log");
    lstrcatW(ini,L"TR2013.Camera.ini");
    DeleteFileW(logfile);
    IMAGE_NT_HEADERS *nt=(void*)(b+((IMAGE_DOS_HEADER*)b)->e_lfanew);
    if(nt->FileHeader.TimeDateStamp!=0x632ce0fa || nt->OptionalHeader.SizeOfImage!=0x24c2000){
        logline("Skipped: game build mismatch.\r\n");return;}
    int shake=option(L"DisableShake",0)==1;
    int yaw=option(L"DisableHorizontalFollow",0)==1;
    int pitch=option(L"DisableVerticalFollow",0)==1;
    int fov=option(L"FovPercent",100);
    if(fov<90 || fov>125)fov=100;
    scale=(float)fov/100.f;
    // Route normal movement to the stock below-threshold paths. They clear
    // the delay counters and allow existing obstruction correction. Separate
    // input processing, scripted controllers and aim are left intact.
    Edit edits[]={
        {0x4f69ed,2,"\x74\x1a",{0xeb,0x1a},shake},
        {0x4f6a71,2,"\x74\x13",{0xeb,0x13},shake},
        {0x91ed5c,2,"\x74\x3f",{0xeb,0x3f},shake},
        {0x91edb7,2,"\x74\x34",{0xeb,0x34},shake},
        {0x91693b,6,"\x0f\x86\xe4\x00\x00\x00",{0x90,0xe9,0xe0,0,0,0},yaw},
        {0x914abb,6,"\x0f\x86\x99\x00\x00\x00",{0x90,0xe9,0x95,0,0,0},pitch},
        {0x920d58,8,"\xf3\x0f\x11\x88\xa0\0\0\0",{0},fov!=100},
        {0x91e825,8,"\xf3\x0f\x11\x80\xa0\0\0\0",{0},fov!=100},
        {0x921328,8,"\xf3\x0f\x11\x80\xa0\0\0\0",{0},fov!=100},
        {0x504722,8,"\xf3\x0f\x11\x80\xa0\0\0\0",{0},fov!=100}
    };
    for(int i=0;i<10;i++){
        Edit *e=edits+i;BYTE *p=b+(e->va-0x400000);
        if(memcmp(p,e->before,e->len)){logline("Skipped: unexpected camera instructions.\r\n");return;}
        if(i>=6){
            memset(e->after,0x90,8); e->after[0]=0xe8;
            DWORD rel=(DWORD)(i==6?explore:other)-(DWORD)(p+5);
            memcpy(e->after+1,&rel,4);
        }
    }
    for(int i=0;i<10;i++){
        Edit *e=edits+i;
        if(e->enable && !change(b+(e->va-0x400000),e->after,e->len)){
            while(i-->0)if(edits[i].enable)change(b+(edits[i].va-0x400000),edits[i].before,edits[i].len);
            logline("Failed to apply camera settings.\r\n");return;
        }
    }
    char line[180];
    wsprintfA(line,"Steam 9573671, 10 sites verified. DisableShake=%d HorizontalFollowOff=%d VerticalFollowOff=%d FovPercent=%d\r\n",shake,yaw,pitch,fov);
    logline(line);
}
BOOL WINAPI DllMain(HINSTANCE h,DWORD why,LPVOID reserved){
    if(why==DLL_PROCESS_ATTACH){DisableThreadLibraryCalls(h);install();}
    return TRUE;
}

