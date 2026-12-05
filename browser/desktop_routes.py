"""Desktop-only presentation routes; the main branch phone/RTC API is unchanged."""
from pathlib import Path
from aiohttp import web
from update_service import register_update_routes
from battle_launcher import register_battle_routes
from result_history import register_history_routes

DESKTOP = Path(__file__).resolve().parent / 'web' / 'desktop'
ASSETS = ('host.js', 'pair-state.mjs', 'song-library.js', 'map-library.js', 'map.css', 'results.css', 'styles.css', 'menu.css',
          'arcane.css', 'pairing.css', 'updates.js', 'updates.css', 'rhythm-wand-ui-background.webm')


def register_desktop_routes(app, local_only):
    register_update_routes(app, local_only)
    register_battle_routes(app, local_only)
    register_history_routes(app, local_only)
    async def home(request):
        local_only(request)
        return web.FileResponse(DESKTOP / 'host.html', headers={'Cache-Control': 'no-store'})

    async def asset(request):
        local_only(request)
        path = (DESKTOP / request.path.lstrip('/')).resolve()
        if not path.is_relative_to(DESKTOP) or not path.is_file():
            raise web.HTTPNotFound()
        return web.FileResponse(path, headers={'Cache-Control': 'no-store'})

    async def basic_pair(request):
        local_only(request)
        return web.FileResponse(DESKTOP.parent / 'pair.html', headers={'Cache-Control': 'no-store'})

    app.router.add_get('/', home)
    app.router.add_get('/host.html', home)
    app.router.add_get('/results', home)
    app.router.add_get('/pair/basic', basic_pair)
    for name in ASSETS:
        app.router.add_get('/' + name, asset)
    app.router.add_get('/music/{filename}', asset)
    app.router.add_get('/maps/{filename}', asset)
    app.router.add_get('/pics/{filename}', asset)
    app.router.add_get('/images/{filename}', asset)
