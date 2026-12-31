#include <stdint.h>

// Exported by MacPet.cs, all for the main thread only. Coordinates are pixels from the top left corner of the desktop.
// A returned pointer is valid until the next call of the same function.

enum { // PetOptions.habits
    PetAvoidText = 1, PetFindSpace = 2, PetTypeAlong = 4, PetFadeWhileTyping = 8, PetShowBones = 16, PetAllowSleep = 32, PetToyReaction = 64,
    PetSafeClick = 128, PetGlasses = 256, PetContextAware = 512, PetLaserTrail = 1024, PetHidden = 2048, PetMusicDance = 4096
};
enum { // PetInput.now
    PetFullscreen = 1, PetMenuOpen = 2, PetOverOwnWindow = 4, PetOwnWindowOpen = 8, PetDeveloping = 16, PetStrained = 32, PetBusy = 64,
    PetKeyHeld = 128, PetTyped = 256, PetMouseUsed = 512
};

typedef struct {
    int32_t character, size, opacity, power, toy, idle_toy, theme, language;
    int32_t shading, outline, fur, eyes, variant, marks, reactions, squad, marker, marker_size; // colours are 0xRRGGBB, -1 for the character's own
    int32_t habits;
} PetOptions;

typedef struct {
    double time, dt, x, y, dpi, music;
    int32_t buttons, clicks;                       // 1 left, 2 right, 4 middle
    int32_t wheel, side_wheel, pointer, key, volume; // pointer: -1 hidden, 0 arrow, 1 text, 2 precise
    int32_t now;
    const char *key_text;
} PetInput;

typedef struct {
    int64_t id;
    const void *pixels;     // premultiplied BGRA
    const double *commands; // drawn on top of the pixels
    const float *sparks;    // twelve numbers each
    int32_t command_count, spark_count, changed, kind; // kind: 0 a picture, 1 the user's own cursor image, 2 the yarn ball
    double x, y, width, height, opacity;
} PetLayer;

// measure: UTF-16 text, its length, em size, width to wrap at (0: one line), width and height of the result.
// grab: fills in the pixels of a part of the screen without this app's windows; called on a background thread, answers 0 when it cannot.
void pet_start(void (*measure)(const uint16_t *, int32_t, double, double, double *), int32_t (*grab)(int32_t, int32_t, int32_t, int32_t, int32_t *));
void pet_screens(const int32_t *frames_and_free_parts, int32_t count);
void pet_text_cursor(int32_t x, int32_t y, int32_t width, int32_t height);

int32_t pet_step(const PetOptions *options, const PetInput *input); // 0 next frame at once, 1 the pet is calm, 2 asleep
const PetLayer *pet_layers(int32_t *count);                         // back to front
const char *pet_cues(void);                                         // sounds to start, separated by spaces; "-" stops the long ones first
const char *pet_state(void);
void pet_forget(void);
void pet_demo(const char *action);
void pet_say(const char *text, double until);
void pet_celebrate(double until);
void pet_perches(const int32_t *frames, int32_t count);
void pet_ball_toggle(int32_t x, int32_t y, double dpi, int32_t theme);
void pet_ball_touch(int32_t grab); // 0 puts it away
int32_t pet_ball_out(void);
const int16_t *pet_clip(const char *name, int32_t *rate, int32_t *channels, int32_t *length);

const PetLayer *pet_preview(const PetOptions *options, double time, double dt, double scale, double x, double y, int32_t press, const char *action);
const PetLayer *pet_portrait(const PetOptions *options, int32_t side, double yaw, int32_t card);
int32_t pet_tint(const PetOptions *options);
const PetLayer *pet_icon(int32_t kind, int32_t id, int32_t side, const PetOptions *options, int32_t accent, int32_t muted);

// Long screenshots: how many rows the page moved between two pictures of it (0: not certain) and the rows at the top and bottom that did not.
int32_t pet_scroll_shift(const void *before, const void *after, int32_t width, int32_t height, int32_t expected, int32_t *fixed_rows);
int32_t pet_scroll_still(const void *before, const void *after, int32_t width, int32_t height);

int32_t pet_count(void);
int32_t pet_group(int32_t character);
const char *pet_text(const char *field, int32_t index, int32_t language, int32_t snip);
const char *pet_ask(const char *question, const char *argument); // an answer that starts with "!" is an error
