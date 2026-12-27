#!/usr/bin/env python3
"""YA-NEC: i tre PDF di doc/ dai testi di data/manuale (gli stessi della linguetta Documenti tecnici).
Uso, dalla radice del repository:  python3 tools/doc/genera_pdf.py
Servono: pip install playwright markdown pypdf, poi playwright install chromium. (aggiunta Claude, 27/12/2026)"""
import html, os, re
import markdown
from playwright.sync_api import sync_playwright

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
os.chdir(ROOT)
VER = open("VERSION", encoding="utf-8").read().strip()
DOCS = [("Manuale.md", "Manuale_d_uso.pdf", "Manuale d'uso"),
        ("Calcolo.md", "Manuale_di_calcolo_e_delle_fonti.pdf", "Manuale di calcolo e delle fonti"),
        ("Citazioni.md", "Citazioni.pdf", "Citazioni")]
CSS = """
@page{size:A4;margin:16mm 16mm 18mm}
*{box-sizing:border-box}
body{font:10.5pt/1.5 "Liberation Sans","DejaVu Sans",sans-serif;color:#1b2430;margin:0}
.testa{background:#1e293b;color:#fff;border-radius:8px;padding:16px 20px;margin-bottom:16px}
.testa h1{margin:0;font-size:21pt;line-height:1.2}.testa p{margin:6px 0 0;color:#cbd5e1}
h2{color:#1d5fc4;font-size:16pt;line-height:1.25;border-bottom:1px solid #cbd5e1;padding-bottom:4px;margin:26px 0 10px}
h3{font-size:12.5pt;margin:20px 0 6px}h4{font-size:11pt;margin:14px 0 4px}
h2,h3,h4{break-after:avoid}p,li{orphans:3;widows:3}
a{color:#1d5fc4;text-decoration:none}
code{font-family:"Liberation Mono","DejaVu Sans Mono",monospace;font-size:9pt;background:#eef2f7;padding:0 3px;border-radius:3px;overflow-wrap:break-word}
pre{background:#eef2f7;padding:8px 10px;border-radius:5px;white-space:pre-wrap;overflow-wrap:anywhere}pre code{padding:0;background:none}
table{border-collapse:collapse;width:100%;margin:8px 0 14px;font-size:9pt;line-height:1.4}
th,td{border:1px solid #cbd5e1;padding:4px 7px;text-align:left;vertical-align:top;overflow-wrap:break-word}
th{background:#e2e8f2}tr{break-inside:avoid}thead{display:table-header-group}
img{max-width:100%;max-height:200mm;display:block;margin:8px auto}
.nota,.att,.formula{border-left:4px solid #3b82f6;background:#eaf2fe;padding:8px 12px;margin:10px 0;break-inside:avoid}
.att{border-color:#e08a00;background:#fff5e2}
.formula{border-color:#94a3b8;background:#f1f5f9;font-family:"Liberation Mono","DejaVu Sans Mono",monospace;font-size:9.5pt;white-space:pre-wrap}
.indice{columns:2;column-gap:28px;padding-left:22px}.indice li{break-inside:avoid;margin:2px 0}
"""

def corpo(md, citazioni):
    righe, ids = md.replace("\r", "").split("\n"), []
    out = []
    for r in righe:
        if r.startswith("# "): continue                                   # il titolo è nella testata
        m = re.match(r"> (NOTA|ATTENZIONE|FORMULA): (.*)", r)
        if m:
            t = {"NOTA": "nota", "ATTENZIONE": "att", "FORMULA": "formula"}[m.group(1)]
            x = html.escape(m.group(2), quote=False) if t == "formula" else re.sub(r"</?p>", "", markdown.markdown(re.sub(r"<(?=\w)", "&lt;", m.group(2))))
            out += ["", f'<div class="{t}">{x}</div>', ""]; continue
        nuovo_elenco = re.match(r"\s*([-*]|\d+\.) ", r) and out and out[-1].strip() and not re.match(r"\s*([-*]|\d+\.) |\s{2,}|\|", out[-1])
        nuova_tab = r.startswith("|") and out and out[-1].strip() and not out[-1].startswith("|")
        if nuovo_elenco or nuova_tab: out.append("")
        if "<" in r: r = "".join(x if i % 2 else x.replace("<", "&lt;") for i, x in enumerate(re.split(r"(`[^`]*`)", r)))  # <versione> e simili sono testo
        out.append(r)
    h = markdown.markdown("\n".join(out), extensions=["tables", "fenced_code", "sane_lists"])
    h = re.sub(r"\[\[Uso: (.*?)\]\]", r"<em>Manuale d'uso, \1</em>", h)
    h = re.sub(r"\[\[Calcolo: (.*?)\]\]", r"<em>Manuale di calcolo, \1</em>", h)
    if citazioni: h = re.sub(r"<td>C(\d+)</td>", r'<td id="C\1">C\1</td>', h)
    def cap(m):
        ids.append(m.group(1)); return f'<h2 id="cap{len(ids)}">{m.group(1)}</h2>'
    return re.sub(r"<h2>(.*?)</h2>", cap, h), ids

with sync_playwright() as p:
    b = p.chromium.launch(); pag = b.new_page()
    for md, pdf, titolo in DOCS:
        testo, capitoli = corpo(open(f"data/manuale/{md}", encoding="utf-8-sig").read(), md == "Citazioni.md")
        indice = "".join(f'<li><a href="#cap{i}">{re.sub(r"^[0-9]+[.] ", "", c)}</a></li>' for i, c in enumerate(capitoli, 1))
        tmp = f"data/manuale/_{md}.html"
        try:
            open(tmp, "w", encoding="utf-8").write(
                f'<!DOCTYPE html><html lang="it"><head><meta charset="utf-8"><title>YA-NEC {VER} - {html.escape(titolo)}</title><style>{CSS}</style></head><body>'
                f'<div class="testa"><h1>YA-NEC {VER} - {html.escape(titolo)}</h1><p>a cura di Costantino IC8TEM</p></div>'
                f'<strong>Indice</strong><ol class="indice">{indice}</ol>{testo}</body></html>')
            pag.goto("file://" + os.path.abspath(tmp)); pag.wait_for_load_state("networkidle")
            rotte = pag.evaluate("[...document.images].filter(i => !i.naturalWidth).map(i => i.src)")
            if rotte: raise SystemExit(f"{md}: immagini mancanti {rotte}")
            pag.pdf(path=f"doc/{pdf}", prefer_css_page_size=True, print_background=True, display_header_footer=True, outline=True, tagged=True, header_template="<span></span>",
                    footer_template=f'<div style="font:7.5pt sans-serif;color:#64748b;width:100%;text-align:center">YA-NEC {VER} - {html.escape(titolo)} - pagina <span class="pageNumber"></span> di <span class="totalPages"></span></div>')
        finally:
            os.remove(tmp)
        print(pdf, len(capitoli), "capitoli")
    b.close()
