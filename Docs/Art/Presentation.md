# Immagini del Triceratops

Sorgente dei modelli: ArtSource/Blender/Triceratops/Triceratops_Final.blend.
La tavola modificabile è
ArtSource/Blender/Triceratops/Presentation/Triceratops_Final_PartsCatalogue.blend.
Le immagini sono in ArtSource/Blender/Triceratops/Previews:

- Triceratops_Final_PartsCatalogue_v2.png: otto pezzi, cranio di profilo e zampe verticali.
- Triceratops_Final_Profile.png: modello completo visto di profilo.
- Final_Base_Empty.png, Final_Base_Assembled.png, Final_Roar.png: presentazione della stazione.
- Pelvis_Refined_2026-10-22.png: dettaglio della rifinitura recente.

La tavola e alcune anteprime precedono gli ultimi ritocchi del modello.
Per aggiornarle usare render_triceratops_parts_catalogue.py oppure
render_triceratops_profile.py in Tools/Blender, eseguiti in background.
Il primo accetta -- --draft per un'anteprima ridotta. Le scale dei pezzi
nella tavola sono individuali e non indicano la scala del gioco.

Queste utility costruiscono scene di presentazione e possono riscrivere
immagini e blend di presentazione; non riscrivono i modelli Unity o il sorgente
finale. I rapporti generati accompagnano il render, senza essere input del gioco.
