#include <stdint.h>

// Exported by MacPet.cs. Coordinates are pixels from the top left corner of the desktop.
// pet_frame returns: left, top, side, pixel address, drawing commands address, command count, rest level.
const double *pet_frame(double time, double dt, double x, double y, double width, double height,
                        double unit, double dpi, double aside_x, double aside_y,
                        int32_t press, int32_t scroll, int32_t grab, int32_t coat);
// Sounds started by the last frame, separated by spaces. "-" stops the long ones first.
const char *pet_sounds(double time, int32_t coat);
int32_t pet_count(void);
int32_t pet_group(int32_t coat);
int32_t pet_lang_count(void);
// The result of pet_sounds and pet_text is valid until the next call of either.
const char *pet_text(int32_t kind, int32_t index, int32_t language);
enum { PetTextGroup, PetTextCharacter, PetTextSize, PetTextLanguage, PetTextSizeTitle, PetTextSound,
       PetTextPause, PetTextQuit, PetTextLanguageTitle, PetTextKey, PetTextAvoidText };
