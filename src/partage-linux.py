#!/usr/bin/python3
"""Partage : le dossier commun avec le PC Windows. Un fichier glissé ici arrive là-bas."""
import os
import socket
import sys
import threading
import time

import gi

gi.require_version("Gtk", "4.0")
gi.require_version("Adw", "1")
from gi.repository import Adw, Gdk, Gio, GLib, Gtk  # noqa: E402

DOSSIER = "@DOSSIER@"
PC = "@PC@"
HOTE = "@HOTE@"


def libre(nom):
    """Un nom qui n'écrase rien : « photo (2).png »."""
    base, ext = os.path.splitext(nom)
    n, essai = 1, nom
    while os.path.exists(os.path.join(DOSSIER, essai)):
        n += 1
        essai = f"{base} ({n}){ext}"
    return os.path.join(DOSSIER, essai)


def contenu():
    """Les fichiers du dossier, du plus récent au plus ancien ; None si le PC Windows ne répond pas."""
    try:
        socket.create_connection((HOTE, 445), 3).close()  # Linux garde la liste en mémoire : elle ne prouve pas qu'il est là
        vus = []
        for f in os.scandir(DOSSIER):
            if f.name.startswith(".") or f.name.lower() in ("desktop.ini", "thumbs.db"):
                continue
            try:
                s = f.stat()
                vus.append((s.st_mtime, f.name, f.is_dir(), s.st_size))
            except OSError:
                pass  # parti entre-temps
        return sorted(vus, reverse=True)[:200]
    except OSError:
        return None


class Fenetre(Adw.ApplicationWindow):
    def __init__(self, app):
        super().__init__(application=app, title="Partage", default_width=460, default_height=560)
        self.vus, self.lit, self.depuis, self.reste = False, False, 0, 0
        barre = Gtk.HeaderBar()
        ajouter = Gtk.Button(icon_name="list-add-symbolic", tooltip_text="Envoyer un fichier")
        ajouter.connect("clicked", lambda *_: self.choisir())
        ouvrir = Gtk.Button(icon_name="folder-open-symbolic", tooltip_text="Ouvrir le dossier")
        ouvrir.connect("clicked", lambda *_: self.montrer(DOSSIER))
        barre.pack_start(ajouter)
        barre.pack_end(ouvrir)

        self.liste = Gtk.ListBox(selection_mode=Gtk.SelectionMode.NONE, css_classes=["boxed-list"], valign=Gtk.Align.START)
        self.liste.connect("row-activated", lambda _, r: self.montrer(os.path.join(DOSSIER, r.nom)))
        marge = Adw.Clamp(child=self.liste, maximum_size=600, margin_top=18, margin_bottom=18, margin_start=14, margin_end=14)
        self.pages = Gtk.Stack(transition_type=Gtk.StackTransitionType.CROSSFADE, vexpand=True)
        self.pages.add_named(Gtk.Spinner(spinning=True, width_request=32, halign=Gtk.Align.CENTER), "attente")
        self.pages.add_named(Gtk.ScrolledWindow(child=marge, hscrollbar_policy=Gtk.PolicyType.NEVER), "liste")
        self.pages.add_named(Adw.StatusPage(icon_name="document-send-symbolic", title="Glisse un fichier ici"), "vide")
        self.pages.add_named(Adw.StatusPage(icon_name="network-offline-symbolic", title=f"{PC} ne répond pas"), "absent")
        self.avance = Gtk.ProgressBar(visible=False, css_classes=["osd"])
        self.infos = Adw.ToastOverlay(child=self.pages)
        tout = Gtk.Box(orientation=Gtk.Orientation.VERTICAL)
        for w in (barre, self.avance, self.infos):
            tout.append(w)
        self.set_content(tout)

        depot = Gtk.DropTarget.new(Gdk.FileList, Gdk.DragAction.COPY)
        depot.connect("drop", lambda _, v, *__: self.envoyer(v.get_files()) or True)
        self.add_controller(depot)
        self.relire()
        GLib.timeout_add_seconds(3, self.relire)

    # Le réseau peut faire attendre : tout ce qui lit le dossier le fait à part.
    def relire(self):
        if self.lit:
            if self.vus is not None and time.monotonic() - self.depuis > 6:  # un PC éteint ne répond pas : il fait attendre
                self.vus = None
                self.pages.set_visible_child_name("absent")
        else:
            self.lit, self.depuis = True, time.monotonic()
            threading.Thread(target=lambda: GLib.idle_add(self.remplir, contenu()), daemon=True).start()
        return True

    def remplir(self, vus):
        self.lit = False
        if vus == self.vus:
            return
        self.vus = vus
        while (r := self.liste.get_row_at_index(0)) is not None:
            self.liste.remove(r)
        for quand, nom, dossier, taille in vus or []:
            r = Adw.ActionRow(title=GLib.markup_escape_text(nom), activatable=True, title_lines=1)
            r.nom = nom
            r.set_subtitle(GLib.DateTime.new_from_unix_local(int(quand)).format("%d/%m %H:%M") + ("" if dossier else "  ·  " + GLib.format_size(taille)))
            genre = "inode/directory" if dossier else Gio.content_type_guess(nom, None)[0]
            r.add_prefix(Gtk.Image(gicon=Gio.content_type_get_icon(genre), pixel_size=32))
            self.liste.append(r)
        self.pages.set_visible_child_name("absent" if vus is None else "liste" if vus else "vide")

    def montrer(self, chemin):
        Gio.AppInfo.launch_default_for_uri_async(Gio.File.new_for_path(chemin).get_uri(), None, None, None)

    def choisir(self):
        self.choix = Gtk.FileChooserNative(title="Envoyer un fichier", transient_for=self, action=Gtk.FileChooserAction.OPEN, select_multiple=True, accept_label="Envoyer")
        self.choix.connect("response", lambda c, r: r == Gtk.ResponseType.ACCEPT and self.envoyer(list(c.get_files())))
        self.choix.show()

    def dire(self, texte):
        self.infos.add_toast(Adw.Toast(title=GLib.markup_escape_text(texte), timeout=4))

    def envoyer(self, fichiers):
        self.reste += 1
        self.avance.set_fraction(0)
        self.avance.set_visible(True)
        threading.Thread(target=self.copier, args=(fichiers,), daemon=True).start()

    def copier(self, fichiers):
        rates, faits = [], 0
        for i, f in enumerate(fichiers):
            nom = f.get_basename()

            def ou(fait, total, i=i):
                GLib.idle_add(self.avance.set_fraction, (i + (fait / total if total else 1)) / len(fichiers))

            try:
                self.un(f, libre(nom), ou)
                faits += 1
            except (GLib.Error, OSError) as e:
                print(e, file=sys.stderr)
                rates.append(nom)
        GLib.idle_add(self.fini, faits, rates)

    def un(self, f, vers, ou):
        if f.query_file_type(Gio.FileQueryInfoFlags.NONE, None) == Gio.FileType.DIRECTORY:
            os.mkdir(vers)
            for e in f.enumerate_children("standard::name", Gio.FileQueryInfoFlags.NONE, None):
                self.un(f.get_child(e.get_name()), os.path.join(vers, e.get_name()), lambda *_: None)
            return
        but = Gio.File.new_for_path(vers)
        try:
            f.copy(but, Gio.FileCopyFlags.TARGET_DEFAULT_PERMS, None, ou)
        except GLib.Error:
            if os.path.exists(vers):
                os.remove(vers)  # pas de fichier à moitié copié
            raise

    def fini(self, faits, rates):
        self.reste -= 1
        self.avance.set_visible(self.reste > 0)
        if rates:
            self.dire("Pas envoyé : " + ", ".join(rates))
        elif faits:
            self.dire("Envoyé" if faits == 1 else f"{faits} fichiers envoyés")
        self.relire()


class Appli(Adw.Application):
    def __init__(self):
        super().__init__(application_id="fr.docks.Partage", flags=Gio.ApplicationFlags.HANDLES_OPEN)

    def do_activate(self):
        (self.get_active_window() or Fenetre(self)).present()

    def do_open(self, fichiers, *_):
        self.do_activate()
        self.get_active_window().envoyer(fichiers)


if __name__ == "__main__":
    GLib.set_prgname("fr.docks.Partage")
    sys.exit(Appli().run(sys.argv))
