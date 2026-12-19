"""Логотип anyone_cancode в PNG: avatar.png (1080×1080, для аватарки Instagram) и wordmark.png."""
from pathlib import Path
from playwright.sync_api import sync_playwright

HERE = Path(__file__).parent
with sync_playwright() as p:
    b = p.chromium.launch()
    pg = b.new_page(viewport={"width": 1600, "height": 1600})
    pg.goto((HERE / "logo.html").as_uri()); pg.wait_for_timeout(1500)
    pg.locator("#avatar").screenshot(path=str(HERE / "avatar.png"))
    pg.locator("#wordmark").screenshot(path=str(HERE / "wordmark.png"))
    b.close()
print("готово:", HERE)
