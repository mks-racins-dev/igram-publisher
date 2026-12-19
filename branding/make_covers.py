"""Обложки Reels для всех уроков: branding/covers/NNN.png (1080×1920, главное — в центре 3:4)."""
from pathlib import Path
from playwright.sync_api import sync_playwright

HERE = Path(__file__).parent
E = lambda s: f"<em>{s}</em>"
COVERS = [
    ("001", f"Зачем нужен {E('SQL')}", f"{E('SELECT')} *<br>FROM товары"),
    ("002", f"Фильтр {E('строк')}", f"{E('WHERE')} цена &gt; 200"),
    ("003", f"Два {E('условия')}", f"{E('AND')} / {E('OR')}"),
    ("004", f"{E('Сортировка')}", f"{E('ORDER BY')} цена<br>{E('DESC')}"),
    ("005", f"Сколько {E('показать')}", f"{E('LIMIT')} 3"),
    ("006", f"Убираем {E('повторы')}", f"SELECT {E('DISTINCT')}<br>город"),
    ("007", f"Поиск по {E('шаблону')}", f"{E('LIKE')} 'к%'"),
    ("008", f"Список и {E('диапазон')}", f"{E('IN')} (…)<br>{E('BETWEEN')} 100 AND 250"),
    ("009", f"Пустые {E('ячейки')}", f"IS {E('NULL')}"),
    ("010", f"Босс-урок {E('№1')}", f"SELECT → WHERE<br>→ ORDER BY → {E('LIMIT')}", "БОСС"),
    ("011", f"Калькулятор {E('кассира')}", f"{E('COUNT')} · {E('SUM')}<br>{E('AVG')}"),
    ("012", f"Раскладываем {E('по корзинам')}", f"{E('GROUP BY')}<br>покупатель_id"),
    ("013", f"Фильтр {E('групп')}", f"{E('HAVING')}<br>SUM(сумма) &gt; 300"),
    ("014", f"Типы {E('данных')}", f"{E('INTEGER')} · {E('TEXT')}<br>{E('DATE')}"),
    ("015", f"Какие бывают {E('базы')}", f"{E('SQL')} vs {E('NoSQL')}"),
    ("016", f"Паспорт {E('строки')}", f"{E('PRIMARY KEY')}"),
    ("017", f"Добавляем {E('строку')}", f"{E('INSERT INTO')}<br>VALUES (…)"),
    ("018", f"Меняем {E('ценник')}", f"{E('UPDATE')} … {E('SET')}"),
    ("019", f"Удаляем {E('строки')}", f"{E('DELETE FROM')}"),
    ("020", f"Босс-урок {E('№2')}", f"{E('CRUD')}", "БОСС"),
    ("021", f"Связи между {E('таблицами')}", f"{E('FOREIGN KEY')}"),
    ("022", f"Склеиваем {E('таблицы')}", f"{E('JOIN')} … {E('ON')}"),
    ("023", f"Никого не {E('теряем')}", f"{E('LEFT JOIN')}"),
    ("024", f"Запрос {E('в запросе')}", f"WHERE цена &gt;<br>({E('SELECT')} AVG…)"),
    ("025", f"Финальный {E('босс')}", f"Junior → {E('MIDDLE')}", "ФИНАЛ"),
]

out = HERE / "covers"; out.mkdir(exist_ok=True)
with sync_playwright() as p:
    b = p.chromium.launch()
    pg = b.new_page(viewport={"width": 1080, "height": 1920})
    for n, t, c, *tag in COVERS:
        pg.goto((HERE / "cover.html").as_uri()); pg.wait_for_load_state("networkidle")
        pg.evaluate("d=>fill(d)", {"n": n, "t": t, "c": c, "p": 0.02 * int(n), "tag": tag[0] if tag else ""})
        pg.wait_for_timeout(200)
        pg.screenshot(path=str(out / f"{n}.png"))
    b.close()
print("готово:", out)
