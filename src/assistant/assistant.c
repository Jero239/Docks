// L'assistant de Docks : le seul morceau qui tourne en administrateur, et seulement si on l'a demandé.
//
// Windows empêche un programme normal de voir le clavier et de toucher aux fenêtres quand une application lancée en
// administrateur est devant. Celui-ci le fait pour le dock, qui reste un programme normal.
//
// Tout programme de la session peut lui parler. Il ne sait donc rien faire de dangereux :
//   - il n'ouvre aucun programme, ne lit aucun fichier, ne prend aucun texte ;
//   - il n'écoute le clavier que lorsqu'une application administrateur est devant ;
//   - il ne prévient que pour des touches qui n'écrivent rien (voir Harmless), jamais pour ce qu'on tape ;
//   - il ne tape jamais rien dans une fenêtre, sauf les cinq touches inutilisées qui appellent le dock ;
//   - sur une fenêtre, il sait la fermer, la réduire, la rendre, et la garder ou non au premier plan.
#ifndef UNICODE
#define UNICODE
#endif
#define _WIN32_WINNT 0x0A00
#include <windows.h>

#define NAME L"DocksAssistant1" // le chiffre change avec ce qu'il sait faire (Assistant.Level dans le dock)
enum { SET = WM_APP + 1, CHORD, ACT, KEY }; // reçus : réglages, touche à surveiller, fenêtre ; envoyé au dock : touche appuyée
enum { START = 1, SNIP = 2, CLIPS = 4, MISSION = 8, FILES = 16, SNIPPING = 32 };
enum { K_CLIPS = 0xE8, K_START = 0x97, K_MISSION = 0x98, K_FILES = 0x99, K_SNIP = 0x9A };
#define MINE 0xD0C5

static HWND dock; static HANDLE alive; static HHOOK hook; static unsigned want; static int chords[64], count, eaten[256]; static BOOL alone; static ULONGLONG lost;

static BOOL Held(int k) { return (GetAsyncKeyState(k) & 0x8000) != 0; }
static void Tap(BYTE k) { keybd_event(k, 0, 0, MINE); keybd_event(k, 0, KEYEVENTF_KEYUP, MINE); }
/// Une touche qui n'écrit rien : F1 à F24, son, musique, navigateur, Pause, Impr. écran, Arrêt défil, ou un raccourci avec Win ou Ctrl + Alt.
static BOOL Harmless(int key, int mods)
{
    return key >= VK_F1 && key <= VK_F24 || key >= 0xA6 && key <= 0xB7 || key == VK_PAUSE || key == VK_SNAPSHOT || key == VK_SCROLL || key > 7 && key < 256 && ((mods & 8) || (mods & 3) == 3);
}

static LRESULT CALLBACK OnKey(int code, WPARAM msg, LPARAM data)
{
    KBDLLHOOKSTRUCT *k = (KBDLLHOOKSTRUCT *)data; if (code != HC_ACTION || k->dwExtraInfo == MINE || k->vkCode > 255 || !dock) return CallNextHookEx(NULL, code, msg, data);
    int key = k->vkCode; BOOL down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN, win = Held(VK_LWIN) || Held(VK_RWIN), shift = Held(VK_SHIFT), ctrl = Held(VK_CONTROL), alt = Held(VK_MENU);
    if (key == VK_LWIN || key == VK_RWIN)
    {
        // La touche Windows seule ouvre le menu du dock ; relâchée après une autre touche, elle n'ouvre pas celui de Windows.
        if (down) { if (!Held(key)) alone = (want & START) && !shift && !ctrl && !alt; }
        else if (alone) { alone = FALSE; Tap(K_START); keybd_event((BYTE)key, 0, KEYEVENTF_KEYUP | KEYEVENTF_EXTENDEDKEY, MINE); return 1; }
        return CallNextHookEx(NULL, code, msg, data);
    }
    if (!down) { if (eaten[key]) { eaten[key] = 0; return 1; } return CallNextHookEx(NULL, code, msg, data); }
    alone = FALSE; BOOL again = eaten[key]; int mods = (alt ? 1 : 0) | (ctrl ? 2 : 0) | (shift ? 4 : 0) | (win ? 8 : 0), call = 0;
    if (!((mods & 3) == 3 && !win && Held(VK_RMENU))) for (int i = 0; i < count; i++) // Alt Gr écrit des caractères : on n'y touche pas
        if (chords[i] == (key | mods << 8) || chords[i] == key && key >= 0xA6 && key <= 0xB7) // le son et la musique, même si une autre touche est tenue
        {
            if (!again && (mods & 9)) Tap(0xFF); // sinon relâcher Win ou Alt ouvrirait un menu
            eaten[key] = 1; PostMessage(dock, KEY, chords[i], again); return 1;
        }
    if (mods == 8) call = key == 'V' && (want & CLIPS) ? K_CLIPS : key == VK_TAB && (want & MISSION) ? K_MISSION : key == 'E' && (want & FILES) ? K_FILES : 0;
    if (mods == 12 && key == 'S' && (want & SNIP)) call = K_SNIP;
    if (call) { eaten[key] = 1; if (!again) Tap((BYTE)call); return 1; }
    if ((want & SNIPPING) && mods == 0 && (key == VK_ESCAPE || key == VK_RETURN)) { eaten[key] = 1; if (!again) PostMessage(dock, KEY, key, 0); return 1; } // l'écran est figé : annuler, ou tout prendre
    return CallNextHookEx(NULL, code, msg, data);
}

/// La fenêtre appartient-elle à une application lancée en administrateur ?
static BOOL High(HWND h)
{
    DWORD pid = 0, n; GetWindowThreadProcessId(h, &pid); if (!pid || pid == GetCurrentProcessId()) return FALSE; HANDLE p = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid), t; if (!p) return FALSE;
    BYTE b[64]; BOOL high = FALSE; if (OpenProcessToken(p, TOKEN_QUERY, &t)) { if (GetTokenInformation(t, TokenIntegrityLevel, b, sizeof b, &n)) { PSID s = ((TOKEN_MANDATORY_LABEL *)b)->Label.Sid; high = *GetSidSubAuthority(s, *GetSidSubAuthorityCount(s) - 1) >= SECURITY_MANDATORY_HIGH_RID; } CloseHandle(t); }
    CloseHandle(p); return high;
}
/// Le clavier n'est écouté que devant une application administrateur : ailleurs, le dock s'en charge.
static void Listen(void)
{
    BOOL on = dock && (want || count) && High(GetForegroundWindow()); if (on == (hook != NULL)) return;
    if (on) { alone = FALSE; ZeroMemory(eaten, sizeof eaten); hook = SetWindowsHookEx(WH_KEYBOARD_LL, OnKey, GetModuleHandle(NULL), 0); } else { UnhookWindowsHookEx(hook); hook = NULL; }
}
static void CALLBACK OnFront(HWINEVENTHOOK e, DWORD what, HWND h, LONG o, LONG c, DWORD thread, DWORD time) { Listen(); }

static void Forget(void) { dock = NULL; want = 0; count = 0; if (alive) CloseHandle(alive); alive = NULL; lost = GetTickCount64(); Listen(); }

static LRESULT Act(int what, HWND h)
{
    if (!IsWindow(h) || GetAncestor(h, GA_ROOT) != h || !IsWindowVisible(h)) return 0;
    switch (what)
    {
        case 1: return PostMessage(h, WM_CLOSE, 0, 0);
        case 2: return ShowWindowAsync(h, SW_MINIMIZE);
        case 3: if (IsIconic(h)) ShowWindowAsync(h, SW_RESTORE); return SetForegroundWindow(h) || 1;
        case 4: case 5: return SetWindowPos(h, what == 4 ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }
    return 0;
}

static LRESULT CALLBACK OnMessage(HWND h, UINT m, WPARAM w, LPARAM l)
{
    switch (m)
    {
        case SET: // les réglages du dock ; ils effacent les touches à surveiller, qui suivent
        {
            DWORD pid = 0; GetWindowThreadProcessId((HWND)l, &pid); HANDLE p = pid ? OpenProcess(SYNCHRONIZE, FALSE, pid) : NULL; if (!p) return 0;
            if (alive) CloseHandle(alive);
            alive = p; dock = (HWND)l; want = (unsigned)w; count = 0; Listen(); return 1;
        }
        case CHORD: if (!dock || count >= 64 || !Harmless(w & 255, (int)(w >> 8 & 15))) return 0; chords[count++] = (int)(w & 0xFFF); Listen(); return 1;
        case ACT: return Act((int)w, (HWND)l);
        case WM_ENDSESSION: if (w) PostQuitMessage(0); return 0;
        case WM_DESTROY: PostQuitMessage(0); return 0;
    }
    return DefWindowProc(h, m, w, l);
}

int WINAPI wWinMain(HINSTANCE me, HINSTANCE x, PWSTR args, int show)
{
    SetDllDirectory(L""); if (FindWindow(NAME, NULL)) return 0; WNDCLASS c = { .lpfnWndProc = OnMessage, .hInstance = me, .lpszClassName = NAME }; RegisterClass(&c);
    HWND h = CreateWindowEx(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, NAME, NAME, WS_POPUP, 0, 0, 0, 0, NULL, NULL, me, NULL); if (!h) return 1;
    for (UINT m = SET; m <= ACT; m++) ChangeWindowMessageFilterEx(h, m, MSGFLT_ALLOW, NULL); // sans quoi un programme normal ne peut pas lui parler
    SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, NULL, OnFront, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS); SetPriorityClass(GetCurrentProcess(), ABOVE_NORMAL_PRIORITY_CLASS); lost = GetTickCount64();
    for (;;)
    {
        // Sans dock depuis vingt secondes (fermé, et pas en train de se relancer), il s'en va.
        DWORD r = MsgWaitForMultipleObjects(alive ? 1 : 0, &alive, FALSE, dock ? INFINITE : 2000, QS_ALLINPUT); if (alive && r == WAIT_OBJECT_0) Forget(); if (!dock && GetTickCount64() - lost > 20000) return 0;
        MSG m; while (PeekMessage(&m, NULL, 0, 0, PM_REMOVE)) { if (m.message == WM_QUIT) return 0; DispatchMessage(&m); }
    }
}
