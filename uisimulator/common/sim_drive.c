/***************************************************************************
 * Simulator script driver (simulator builds only).
 *
 * If RB_SIM_SCRIPT names a file, a background thread replays it as SDL key
 * events so the UI can be driven and screenshotted without a person at the
 * keyboard. One command per line:
 *
 *   wait MS          sleep
 *   key NAME [MS]    press and release a key (hold MS, default 60)
 *   shot             take a screendump (same as F5)
 *   quit             close the simulator
 *
 * NAME is up, down, left, right, enter, back, menu, play, volup, voldown,
 * prev, next. Lines starting with # are ignored.
 ****************************************************************************/
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <SDL.h>
#include "sim_drive.h"

static const struct { const char *name; SDL_Keycode key; } keys[] = {
    { "up", SDLK_UP }, { "down", SDLK_DOWN }, { "left", SDLK_LEFT },
    { "right", SDLK_RIGHT }, { "enter", SDLK_RETURN }, { "back", SDLK_ESCAPE },
    { "menu", SDLK_m }, { "play", SDLK_SPACE }, { "volup", SDLK_KP_PLUS },
    { "voldown", SDLK_KP_MINUS }, { "prev", SDLK_LEFTBRACKET },
    { "next", SDLK_RIGHTBRACKET }, { "shot", SDLK_F5 },
};

static void push_key(SDL_Keycode key, int down)
{
    SDL_Event ev;
    memset(&ev, 0, sizeof(ev));
    ev.type = down ? SDL_KEYDOWN : SDL_KEYUP;
    ev.key.state = down ? SDL_PRESSED : SDL_RELEASED;
    ev.key.keysym.sym = key;
    SDL_PushEvent(&ev);
}

static void tap(SDL_Keycode key, int hold_ms)
{
    push_key(key, 1);
    SDL_Delay(hold_ms);
    push_key(key, 0);
}

static int drive(void *data)
{
    FILE *f = fopen((const char *)data, "r");
    char line[128], word[32], arg[32];
    if (!f)
        return 1;
    SDL_Delay(1500); /* let the UI come up */
    while (fgets(line, sizeof(line), f))
    {
        int n = sscanf(line, "%31s %31s", word, arg);
        if (n < 1 || word[0] == '#')
            continue;
        if (!strcmp(word, "wait") && n == 2)
            SDL_Delay(atoi(arg));
        else if (!strcmp(word, "shot"))
            tap(SDLK_F5, 60);
        else if (!strcmp(word, "quit"))
        {
            SDL_Event ev;
            memset(&ev, 0, sizeof(ev));
            ev.type = SDL_QUIT;
            SDL_PushEvent(&ev);
        }
        else if (!strcmp(word, "key") && n >= 2)
        {
            int hold = 60;
            char extra[16];
            if (sscanf(line, "%*s %*s %15s", extra) == 1)
                hold = atoi(extra);
            for (size_t i = 0; i < sizeof(keys) / sizeof(keys[0]); i++)
                if (!strcmp(keys[i].name, arg))
                    tap(keys[i].key, hold);
        }
        SDL_Delay(120);
    }
    fclose(f);
    return 0;
}

void sim_drive_init(void)
{
    const char *script = getenv("RB_SIM_SCRIPT");
    if (script && *script)
        SDL_CreateThread(drive, "simdrive", (void *)script);
}
