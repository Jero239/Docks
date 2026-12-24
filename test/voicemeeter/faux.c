/* Un faux Voicemeeter Banana pour les essais : il garde ses réglages dans le fichier etat.txt, à côté de lui.
   Le premier nombre du fichier « ouvert.txt » dit s'il est lancé. */
#include <windows.h>
#include <stdio.h>
#include <string.h>
#define API __declspec(dllexport) long __stdcall
static struct { const char *name; float v; } P[] = { {"Bus[0].Gain", -10}, {"Bus[0].Mute", 0}, {"Bus[1].Gain", 0}, {"Bus[1].Mute", 0}, {"Bus[2].Gain", 0}, {"Bus[2].Mute", 0}, {"Strip[0].Gain", 0}, {"Strip[0].Mute", 0}, {"Strip[1].Gain", 0}, {"Strip[1].Mute", 0}, {"Strip[2].Gain", 0}, {"Strip[2].Mute", 0} };
static struct { const char *name; const wchar_t *v; } T[] = { {"Bus[0].device.name", L"Casque (Essai A)"}, {"Bus[1].device.name", L"Enceintes (Essai B)"}, {"Bus[1].Label", L"Salon"}, {"Strip[0].device.name", L"Micro (Essai C)"} };
static char dir[MAX_PATH];
BOOL WINAPI DllMain(HINSTANCE h, DWORD why, LPVOID r) { if (why == DLL_PROCESS_ATTACH) { GetModuleFileNameA(h, dir, MAX_PATH); *(strrchr(dir, '\\') + 1) = 0; } return TRUE; }
static FILE *Open(const char *n, const char *mode) { char p[MAX_PATH + 20]; sprintf(p, "%s%s", dir, n); return fopen(p, mode); }
static int Up(void) { int v = 0; FILE *f = Open("ouvert.txt", "r"); if (f) { fscanf(f, "%d", &v); fclose(f); } return v; }
static void Save(void) { FILE *f = Open("etat.txt", "w"); if (!f) return; for (int i = 0; i < sizeof P / sizeof *P; i++) fprintf(f, "%s=%.1f\n", P[i].name, P[i].v); fclose(f); }
API VBVMR_Login(void) { Save(); return Up() ? 0 : 1; }
API VBVMR_Logout(void) { FILE *f = Open("parti.txt", "w"); if (f) fclose(f); return 0; }
API VBVMR_GetVoicemeeterType(long *t) { if (!Up()) return -2; *t = 2; return 0; }
/* « regle.txt » : un réglage changé ailleurs que par le dock, comme dans la fenêtre de Voicemeeter. */
static void Else(void) { char n[60], p[MAX_PATH + 20]; float v; FILE *f = Open("regle.txt", "r"); if (!f) return; int ok = fscanf(f, "%59s %f", n, &v) == 2; fclose(f); if (!ok) return; sprintf(p, "%sregle.txt", dir); DeleteFileA(p); for (int i = 0; i < sizeof P / sizeof *P; i++) if (!strcmp(P[i].name, n)) P[i].v = v; Save(); }
API VBVMR_IsParametersDirty(void) { if (!Up()) return -2; Else(); return 0; }
API VBVMR_GetParameterFloat(char *n, float *v) { if (!Up()) return -2; for (int i = 0; i < sizeof P / sizeof *P; i++) if (!strcmp(P[i].name, n)) { *v = P[i].v; return 0; } return -3; }
API VBVMR_SetParameterFloat(char *n, float v) { if (!Up()) return -2; for (int i = 0; i < sizeof P / sizeof *P; i++) if (!strcmp(P[i].name, n)) { P[i].v = v; Save(); return 0; } return -3; }
API VBVMR_GetParameterStringW(char *n, wchar_t *v) { if (!Up()) return -2; *v = 0; for (int i = 0; i < sizeof T / sizeof *T; i++) if (!strcmp(T[i].name, n)) wcscpy(v, T[i].v); return 0; }
