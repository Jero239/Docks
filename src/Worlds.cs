namespace Docks
{
    /// <summary>
    /// Les fonds animés des paroles sur le bureau, calculés pour chaque pixel par la carte graphique. Tous sont dessinés ici, sans image ni vidéo,
    /// avec quatre couleurs prises à la pochette : c0 et c1 les plus vives, c2 la plus claire, c3 la plus sombre.
    /// « coup » : la basse du moment ; « aigu » : les sons aigus ; « course » : un temps qui s'accélère sur les basses ; « eclair » : la lueur d'un éclair, et « numero » lequel.
    /// </summary>
    static class Worlds
    {
        public static readonly (string shader, string name)[] All = { ("Relief", "Lignes de relief"), ("Vagues", "Vagues de soie"), ("Blocs", "Champ de blocs"), ("Planete", "Planète"), ("Meteores", "Météores"), ("Aurore", "Aurore"), ("Orage", "Orage"), ("Bassin", "Bassin de carpes") };

        public const string Code = @"
cbuffer Etat : register(b0) { float2 taille; float temps; float coup; float4 c0; float4 c1; float4 c2; float4 c3; float aigu; float course; float eclair; float numero; };
struct Coin { float4 at : SV_Position; float2 uv : TEXCOORD0; };
Coin Plein(uint n : SV_VertexID) { Coin c; c.uv = float2((n << 1) & 2, n & 2); c.at = float4(c.uv * float2(2, -2) + float2(-1, 1), 0, 1); return c; }
// ---- Commun
float hasard(float2 p) { float3 q = frac(float3(p.xyx) * .1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
float2 hasard2(float2 p) { return float2(hasard(p), hasard(p + 71.7)); }
float bruit(float2 p) { float2 i = floor(p), f = p - i; f = f * f * (3. - 2. * f); return lerp(lerp(hasard(i), hasard(i + float2(1., 0.)), f.x), lerp(hasard(i + float2(0., 1.)), hasard(i + float2(1., 1.)), f.x), f.y); }
float nuage(float2 p) { float s = 0., a = .5; [loop] for (int i = 0; i < 5; i++) { s += a * bruit(p); p = float2(p.x * 1.6 - p.y * 1.2, p.x * 1.2 + p.y * 1.6) + 7.3; a *= .5; } return s; }
float2 tourne(float2 p, float a) { float c = cos(a), s = sin(a); return float2(c * p.x - s * p.y, s * p.x + c * p.y); }
float3 etoiles(float2 p, float dense)
{
    float3 r = float3(0., 0., 0.);
    for (int k = 0; k < 2; k++) { float g = k == 0 ? 26. : 47.; float2 q = p * g, i = floor(q), o = hasard2(i + float(k) * 31.); float d = length(q - i - .2 - .6 * o), h = hasard(i + 5.1); float on = step(1. - dense, h); r += on * smoothstep(.11, 0., d) * (.35 + .65 * sin(temps * (1. + 3. * o.x) + 40. * h) * .5 + .9 * aigu * o.y); }
    return r;
}
float3 fin(float3 c, float2 at) { c = c / (1. + .35 * max(c.r, max(c.g, c.b))); return saturate(c + (hasard(at) - .5) / 255.); }

// ---- Une carte de relief qui glisse : les basses la soulevent au milieu, les aigus parcourent ses lignes.
float4 Relief(Coin c) : SV_Target
{
    float2 p = (c.uv - .5) * float2(taille.x / taille.y, 1.); float2 q = p * 1.15 + float2(course * .035, temps * .012); float2 w = float2(nuage(q + 3.1), nuage(q + 11.7));
    float h = nuage(q + 1.35 * w) + .13 * coup * exp(-3.2 * dot(p, p)); float f = h * 20., e = fwidth(f) + 1e-4; float d = abs(frac(f) - .5); d = .5 - d; float fine = 1. - smoothstep(0., 1.5, d / e);
    float g = f / 5., eg = fwidth(g) + 1e-4, dg = .5 - abs(frac(g) - .5); float large = 1. - smoothstep(.4, 2.4, dg / eg); float lueur = exp(-d / e * .16);
    float t = smoothstep(.25, .8, h); float3 fond = lerp(c3.rgb * .55, lerp(c1.rgb, c0.rgb, t) * .34, t * t); float passe = .5 + .5 * sin(h * 26. - temps * 2.2);
    float3 ligne = lerp(c1.rgb, lerp(c0.rgb, c2.rgb, .45), t); float3 r = fond + ligne * (fine * (.34 + .3 * passe * (.4 + aigu)) + large * (.5 + .5 * coup) + lueur * (.05 + .2 * coup) * t);
    return float4(fin(r, c.at.xy), 1.);
}
// ---- Des plis de soie, l'un devant l'autre ; chaque bord prend la lumiere.
float4 Vagues(Coin c) : SV_Target
{
    float x = (c.uv.x - .5) * taille.x / taille.y, y = c.uv.y; float3 r = lerp(c3.rgb * .5, lerp(c3.rgb, c1.rgb, .35) * .6, y); r += c0.rgb * .22 * exp(-5. * length(float2(x - .35, y - .28))) * (1. + coup);
    [loop] for (int i = 0; i < 11; i++)
    {
        float k = float(i) / 10., s = float(i) * 1.7, v = course * (.1 + .05 * k); float haut = .2 + .76 * k; float a = (.05 + .035 * k) * (1. + .9 * coup * (1. - .4 * k));
        float b = haut + a * (sin(x * (1.5 + .25 * k) + s + v * 2.) + .6 * sin(x * 2.9 - s * 1.3 - v * 1.4) + .35 * sin(x * 5.3 + s * 2.1 + v * 2.3)); float d = y - b, e = 1.5 / taille.y;
        float m = smoothstep(-e, e, d); float pli = .5 + .5 * sin(x * 2.2 + s * 2.4 - d * 16. + v); float3 t = lerp(c1.rgb, c0.rgb, .5 + .5 * sin(s * 1.1 + x * .8)); t = lerp(t, c3.rgb, .25 + .5 * k);
        float3 f = t * (.24 + .5 * exp(-d * 9.) + .16 * pli) * (1. - .28 * k); f += lerp(t, c2.rgb, .6) * exp(-max(d, 0.) * 150.) * (.3 + .55 * coup + .5 * aigu * pli); r = lerp(r * (1. - .35 * exp(-abs(min(d, 0.)) * 26.)), f, m);
    }
    return float4(fin(r, c.at.xy), 1.);
}
// ---- Une plaine de blocs vue de haut : les basses y font courir une onde.
float hauteur(float2 i) { float h = hasard(i), d = length(i - float2(0., 9.)); float onde = .5 + .5 * sin(d * .62 - course * 1.9); return .25 + 1.15 * h * h + 1.25 * onde * onde * onde * (.35 + .65 * coup) + 1.5 * coup * step(.72, hasard(i + 9.)) * h; }
float4 Blocs(Coin c) : SV_Target
{
    float2 p = (c.uv - .5) * float2(taille.x / taille.y, 1.) * float2(1., -1.); float3 o = float3(course * .0 + sin(temps * .05) * 3., 8.6, -4.5), v = normalize(float3(p.x * 1.05, p.y * 1.05 - .78, 1.)); v.xz = tourne(v.xz, .42 + .1 * sin(temps * .04));
    float t0 = (3.9 - o.y) / v.y; float3 a = o + v * max(t0, 0.); float2 i = floor(a.xz), pas = sign(v.xz), inv = 1. / max(abs(v.xz), 1e-4); float2 bord = (step(0., v.xz) + (i - a.xz) * pas * 1.) ; bord = float2(v.x > 0. ? i.x + 1. - a.x : a.x - i.x, v.z > 0. ? i.y + 1. - a.z : a.z - i.y) * inv;
    float t = 0., tt = 0.; float cote = 0.; float3 r = float3(0., 0., 0.); bool vu = false; float h = 0.; float face = 0.; float yy = 0.;
    [loop] for (int n = 0; n < 46; n++)
    {
        h = hauteur(i); float sort = min(bord.x, bord.y); float y1 = a.y + v.y * t; if (y1 <= h && n > 0) { vu = true; tt = t; yy = y1; face = cote; break; }
        float y2 = a.y + v.y * sort; if (y2 <= h) { vu = true; tt = (h - a.y) / v.y; yy = h; face = 0.; break; }
        t = sort; if (bord.x < bord.y) { bord.x += inv.x; i.x += pas.x; cote = 1.; } else { bord.y += inv.y; i.y += pas.y; cote = 2.; }
    }
    if (vu)
    {
        float3 q = a + v * tt; float2 l = frac(q.xz); float n = hasard(i + 3.); float3 t3 = lerp(c1.rgb, c0.rgb, smoothstep(.2, .8, nuage(i * .13 + 2.))); t3 = lerp(t3, c2.rgb, .35 * step(.86, n)); float feu = smoothstep(.9, 2.8, h);
        if (face == 0.) { float b = min(min(l.x, 1. - l.x), min(l.y, 1. - l.y)); r = t3 * (.2 + .95 * feu * (.55 + .6 * coup)) * (.72 + .28 * smoothstep(0., .08, b)); r += lerp(t3, c2.rgb, .6) * (1. - smoothstep(.03, .07, b)) * (.1 + .5 * feu + .25 * aigu * n); }
        else { float bas = saturate((h - yy) / 1.6); r = t3 * (face == 1. ? .17 : .09) * (1. - .7 * bas) * (1. + 1.6 * feu * exp(-3. * (h - yy))); }
        float loin = length(q - o); r = lerp(r, c3.rgb * .42, smoothstep(13., 34., loin));
    }
    else r = c3.rgb * .42;
    return float4(fin(r * 1.15, c.at.xy), 1.);
}
// ---- Une planete rayee et ses anneaux ; son air s'illumine sur les basses.
float4 Planete(Coin c) : SV_Target
{
    float2 p = (c.uv - .5) * float2(taille.x / taille.y, 1.); float3 r = c3.rgb * .22 + etoiles(p + temps * .0015, .5) * lerp(float3(1., 1., 1.), c2.rgb, .5); float neb = nuage(p * 1.7 + 4.); r += lerp(c1.rgb, c0.rgb, neb) * pow(neb, 4.) * .75;
    float2 o = float2(.42, .16); float R = .47 * (1. + .018 * coup); float2 q = (p - o) / R; float d = length(q); float2 a = tourne(q, .38); float anneau = length(float2(a.x, a.y * 4.3)); float2 sol = normalize(float2(-.72, -.55));
    float air = exp(-max(d - 1., 0.) * (7. - 3. * coup)); r += lerp(c0.rgb, c2.rgb, .25) * air * (.2 + .6 * coup) * saturate(.55 + .6 * dot(q / max(d, .001), sol));
    float an = smoothstep(1.28, 1.34, anneau) * (1. - smoothstep(2.12, 2.2, anneau)); float raies = .35 + .65 * bruit(float2(anneau * 34., 1.)); raies *= .55 + .45 * smoothstep(.02, .05, abs(anneau - 1.78)); float grain = .8 + .2 * bruit(float2(atan2(a.y * 4.3, a.x) * 30. + temps * .25, anneau * 60.));
    float ombre = 1. - .85 * smoothstep(1.08, .8, length(q - sol * dot(q, sol))) * smoothstep(-.1, .55, -dot(q, sol)); float3 rg = lerp(c1.rgb, c2.rgb, .25 + .5 * bruit(float2(anneau * 9., 4.))) * raies * grain * ombre * (.5 + .45 * coup); bool derriere = a.y < 0.;
    if (derriere) r = lerp(r, rg, an * .82);
    if (d < 1.)
    {
        float z = sqrt(1. - d * d); float3 n = float3(a, z); float lon = atan2(n.x, n.z) + course * .03, lat = n.y; float w = nuage(float2(lon * 2.2, lat * 5.)); float b = bruit(float2(lat * 9. + 1.7 * w, 2.)) * .65 + .35 * nuage(float2(lon * 3. + w, lat * 17.));
        float3 t = lerp(c1.rgb, c0.rgb, smoothstep(.3, .7, b)); t = lerp(t, c2.rgb, .45 * smoothstep(.62, .85, b)); t = lerp(t, c3.rgb, .5 * smoothstep(.34, .15, b)); float3 m = float3(q, z); float jour = saturate(dot(m, normalize(float3(sol * 1.0, .42)))); float bordair = pow(1. - z, 3.);
        float3 s = t * (.02 + 1.0 * jour) + lerp(c0.rgb, c2.rgb, .4) * bordair * jour * (.7 + .8 * coup); float ao = exp(-abs(a.y + .2) * 24.) * .35; s *= 1. - ao; r = lerp(r, s, smoothstep(1., 1. - 3. / (R * taille.y), d));
    }
    if (!derriere) r = lerp(r, rg, an * .88);
    return float4(fin(r, c.at.xy), 1.);
}
// ---- On file entre les etoiles ; les basses donnent l'elan et font eclater les meteores.
float4 Meteores(Coin c) : SV_Target
{
    float2 p = (c.uv - float2(.56, .46)) * float2(taille.x / taille.y, 1.); float d = length(p), a = atan2(p.y, p.x); float neb = nuage(p * 1.5 / (.35 + d) * .5 + float2(a * .6, course * .05)); float3 r = c3.rgb * .24 + lerp(c1.rgb, c0.rgb, neb) * pow(neb, 3.) * .62; r += lerp(c0.rgb, c2.rgb, .4) * (.05 + .16 * coup) / (.16 + d * 2.6);
    [loop] for (int k = 0; k < 4; k++)
    {
        float n = 30. + 26. * float(k), g = (a / 6.2831853 + .5) * n + float(k) * .37, i = floor(g), h = hasard(float2(i, float(k) * 7. + 1.)), v = .1 + .2 * h; float z = frac(h * 9.1 + course * v), tour = floor(h * 9.1 + course * v); float on = step(.62, hasard(float2(i + tour * 3.7, float(k) * 3. + 2.)));
        float tete = pow(z, 2.4) * 1.45 + .03, queue = tete * (.16 + .22 * coup); float l = (tete - d) / max(queue, .001); float corps = step(0., l) * exp(-max(l, 0.) * 3.); float large = abs(frac(g) - .5) / n * 6.28 * d * 900.; float gros = .7 + 2.4 * z; float trait = exp(-large * large / (gros * gros)); float3 t = h > .8 ? c2.rgb : h > .4 ? c0.rgb : c1.rgb;
        r += on * t * corps * trait * smoothstep(.02, .3, z) * smoothstep(.03, .2, d) * (.6 + .7 * coup) * (1. - smoothstep(.3, .5, abs(frac(g) - .5))); float2 dir = float2(cos((i + .5) / n * 6.2831853 - 3.14159265 - float(k) * .37 / n * 6.2831853), sin((i + .5) / n * 6.2831853 - 3.14159265 - float(k) * .37 / n * 6.2831853)); float s = length(p - dir * tete); r += on * lerp(t, float3(1., 1., 1.), .5) * .00042 * (1. + 2.6 * coup) * z / (s * s + .00022) * (1. - smoothstep(.2, .5, abs(frac(g) - .5)));
    }
    return float4(fin(r, c.at.xy), 1.);
}
// ---- Une aurore au-dessus d'un lac, ses rideaux grandissent sur les basses.
float3 ciel(float2 p)
{
    float3 r = lerp(lerp(c3.rgb, c1.rgb, .25) * .42, c3.rgb * .16, saturate(-p.y * 1.5)); r += etoiles(p, .42) * smoothstep(.02, -.3, p.y) * .8;
    for (int k = 0; k < 3; k++)
    {
        float s = float(k) * 3.7, x = p.x * (1. + .2 * float(k)); float base = -.1 - .085 * float(k) + .1 * sin(x * 1.5 + s + course * .09) + .07 * (nuage(float2(x * 1.3 + s, course * .05)) - .5) * 2.; float pli = nuage(float2(x * 3.2 + .8 * sin(x * 2.1 + course * .12) + s, temps * .05 + s)); float d = base - p.y; float haut = (.1 + .28 * pli) * (1. + .8 * coup);
        float rai = .45 + .55 * bruit(float2(x * 46. + 6. * pli + s, temps * .5)); rai = lerp(rai, 1., .35 - .3 * aigu); float i = smoothstep(-.02, .012, d) * exp(-max(d, 0.) / haut) * (.25 + 1.2 * pli * pli) * rai; float3 t = lerp(lerp(c0.rgb, c2.rgb, .25), c1.rgb, saturate(d / haut * .55)); r += t * i * (.62 + .75 * coup) * (1. - .2 * float(k)); r += t * exp(-abs(d) * 9.) * .05 * (1. + coup);
    }
    return r;
}
float4 Aurore(Coin c) : SV_Target
{
    float2 p = (c.uv - float2(.5, .68)) * float2(taille.x / taille.y, 1.); float mont = -.02 - .1 * pow(nuage(float2(p.x * 1.6 + 8., 3.)), 1.4) - .03 * bruit(float2(p.x * 7., 1.)) * .6; float3 r;
    if (p.y < 0.) { r = ciel(p); float e = 1.5 / taille.y; r = lerp(r, c3.rgb * .07, smoothstep(-e, e, p.y - mont)); }
    else { float f = .02 + p.y; float ride = (bruit(float2(p.x * 9. / (f * 3. + .3), log(f) * 26. - temps * .7)) - .5) * .05 * (p.y * 2.6 + .12) * (1. + coup); float2 m = float2(p.x + ride * .6, -p.y * .92 + ride * 2.); r = ciel(m); float mm = -.02 - .1 * pow(nuage(float2(m.x * 1.6 + 8., 3.)), 1.4); r = lerp(r, c3.rgb * .05, smoothstep(-.006, .006, m.y - mm)); r = r * (.62 - .5 * p.y) + c3.rgb * .03; }
    return float4(fin(r * 1.12, c.at.xy), 1.);
}
// ---- Un orage : la pluie file, et une basse forte allume un eclair dans les nuages.
float4 Orage(Coin c) : SV_Target
{
    float2 p = (c.uv - float2(.5, .5)) * float2(taille.x / taille.y, 1.); float y = p.y + .5; float2 q = float2(p.x / (.5 + y * .9), 1.1 / (.34 + y)) * 1.25; float2 w = float2(nuage(q + float2(temps * .03, course * .02)), nuage(q * 1.3 + 5.)); float n = nuage(q * 1.5 + 1.5 * w + float2(course * .035, 0.)); float ciel_ = 1. - smoothstep(.42, .86, y);
    float ix = (hasard(float2(numero, 1.)) - .5) * 1.5 + .15, lu = exp(-2.6 * length(float2(p.x - ix, (y - .2) * 1.5))); float3 r = lerp(c3.rgb * .22, lerp(c1.rgb, c3.rgb, .35) * .5, smoothstep(.3, .8, n) * ciel_); r += lerp(c0.rgb, c1.rgb, n) * .16 * smoothstep(.45, .9, n) * ciel_ * (1. + 1.4 * coup); r += lerp(c2.rgb, c0.rgb, .35) * eclair * lu * (.35 + 1.9 * smoothstep(.3, .75, n)) * (.35 + .65 * ciel_);
    float x = p.x - ix, pas = 0.; float2 z = float2(numero * 3.1, 0.); pas = (nuage(float2(y * 5., z.x)) - .5) * .42 + (bruit(float2(y * 26., z.x + 4.)) - .5) * .05; float trait = abs(x - pas * smoothstep(.1, .4, y)); float b = smoothstep(.16, .22, y) * (1. - smoothstep(.8, .83, y)); r += (lerp(c2.rgb, float3(1., 1., 1.), .6) * smoothstep(3.2 / taille.y, .6 / taille.y, trait) + c2.rgb * .012 / (trait + .018)) * b * eclair;
    float x2 = x - pas - (y - .42) * .75 - (bruit(float2(y * 22., z.x + 9.)) - .5) * .06; r += c2.rgb * (smoothstep(2.2 / taille.y, .4 / taille.y, abs(x2)) + .003 / (abs(x2) + .012)) * smoothstep(.42, .45, y) * (1. - smoothstep(.56, .64, y)) * eclair * .8;
    float sol = smoothstep(.825, .835, y + .02 * (nuage(float2(p.x * 3., 2.)) - .5)); r = lerp(r, c3.rgb * .07 + lerp(c1.rgb, c0.rgb, .5) * .12 * exp(-(y - .83) * 14.) * (1. + coup) + c2.rgb * eclair * .25 * exp(-3. * abs(x)) * exp(-(y - .83) * 9.), sol);
    [loop] for (int k = 0; k < 4; k++) { float e = 1. + .7 * float(k); float2 g = tourne(p, .13) * float2(34. * e, 1.7 * e); g.y -= temps * (4.2 + float(k)) ; g.x += float(k) * 13.; float2 i = floor(g), f = g - i; float h = hasard(i); float l = smoothstep(.1, .0, abs(f.x - .2 - .6 * h)) * smoothstep(0., .5, f.y) * smoothstep(1., .55, f.y) * step(.45, hasard(i + 3.)); r += lerp(c0.rgb, c2.rgb, .6) * l * (.1 + .12 * coup + .3 * eclair) / e; }
    return float4(fin(r * 1.15, c.at.xy), 1.);
}
// ---- Un bassin vu de dessus : les carpes s'ecartent sur les basses, puis se retrouvent.
float4 Bassin(Coin c) : SV_Target
{
    float2 p = (c.uv - .5) * float2(taille.x / taille.y, 1.); float2 q = p * 4.2; float v = temps * .35; for (int i = 0; i < 3; i++) { q += .55 * float2(sin(q.y * 1.7 + v + float(i) * 2.1), cos(q.x * 1.5 - v * .8 + float(i))); } float caus = pow(saturate(.5 + .5 * sin(q.x * 2.6 + q.y * 1.5)), 16.) + .6 * pow(saturate(.5 + .5 * sin(q.y * 3.1 - q.x * 1.7)), 18.);
    float2 dev = .012 * float2(cos(q.x * 2.), sin(q.y * 2.)) * (1. + coup); float fond = nuage(p * 3. + 6.); float3 r = lerp(c3.rgb * .3, lerp(c3.rgb, c1.rgb, .5) * .5, fond * .8 + .2 * (1. - length(p))); r += lerp(c1.rgb, c2.rgb, .3) * caus * (.06 + .1 * coup + .05 * aigu); float e = 1.3 / taille.y; p += dev;
    [loop] for (int j = 0; j < 20; j++)
    {
        float k = float(j), h = hasard(float2(k, 3.)), g = hasard(float2(k, 8.)), a = course * (.1 + .07 * h) + k * 2.399, rr = (.16 + .44 * sqrt((k + .5) / 20.)) * (1. + .16 * coup * (.5 + g)); float2 o = float2(cos(a) * rr * 1.45, sin(a * (1. + .08 * (g - .5))) * rr * .86) + .035 * float2(sin(a * 3. + k), cos(a * 2.3 + k)); float2 av = normalize(float2(-sin(a) * 1.45, cos(a) * .86) + .22 * float2(cos(a * 3. + k), -sin(a * 2.3 + k)));
        float L = .062 + .05 * g; float2 d = p - o; if (dot(d, d) > L * L * 6.) continue; float2 om = d - float2(.018, .024); for (int s = 0; s < 2; s++)
        {
            float2 m = s == 0 ? om : d; float x = dot(m, av) / L, y = dot(m, float2(-av.y, av.x)) / L; float t = saturate((1. - x) * .5); y += .2 * t * t * sin(temps * (5. + 3. * h) + k * 2. - t * 4. + course * 1.5); float corps = .25 * sqrt(max(0., 1. - x * x)) * (1. - .55 * t); float bd = abs(y) - corps; float qu = x < -.72 && x > -1.5 ? abs(y) - (.03 + .34 * (-.72 - x)) * (1. - .25 * step(-1.25, x) * 0.) : 1.; float na = length(float2((x - .28) * 1.6 + abs(y) * .9, abs(y) - .3)) - .17; float di = abs(x) <= 1. ? bd : 1.; float df = min(di, min(qu, na + .02)); float f = smoothstep(e / L, -e / L, df);
            if (s == 0) { r *= 1. - .5 * smoothstep(.16, -.1, df); } else { float tache = smoothstep(.48, .6, nuage(float2(x * 1.7 + k * 5., y * 2.4 + k))); float3 base = h < .2 ? c0.rgb : lerp(c2.rgb, float3(1., 1., 1.), .35); float3 t3 = h < .2 ? lerp(c0.rgb, c2.rgb, .5) : h < .65 ? c0.rgb : c1.rgb; float3 pe = lerp(base, t3, tache); float rond = saturate(1. - abs(y) / max(corps, .02)); pe *= .42 + .5 * rond + .1 * caus; if (di >= 0.) pe = lerp(pe, base * .55, .6); float oeil = smoothstep(.05, .03, length(float2(x - .78, abs(y) - .085))); pe = lerp(pe, c3.rgb * .1, oeil); r = lerp(r, pe * (.8 + .35 * coup), f * (di < 0. ? .96 : .6)); }
        }
    }
    r += c2.rgb * caus * .05; return float4(fin(r, c.at.xy), 1.);
}
";
    }
}
