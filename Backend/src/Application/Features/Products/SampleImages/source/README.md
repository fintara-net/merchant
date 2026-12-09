# Sample product pictures

Drawn for this project (no photos, no logos, nothing downloaded). `make_sample_images.py` writes
one SVG per seeded SKU; each is rendered to an 800×800 PNG with headless Chrome:

    python3 make_sample_images.py
    for f in *.svg; do google-chrome --headless=new --hide-scrollbars --window-size=800,800 \
      --screenshot="${f%.svg}.png" "file://$PWD/$f"; done

The PNGs one folder up are embedded in the Application assembly (`SampleImages.<SKU>.png`) and
saved through file storage by `ProductCatalogSeeder` on demo servers.
