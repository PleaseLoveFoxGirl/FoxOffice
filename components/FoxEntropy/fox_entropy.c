// SPDX-License-Identifier: MIT
/* OS CSPRNG output, optionally mixed with the x86 RDRAND hardware source.
 * RDRAND is never the sole source. A hardware failure causes a clean OS-only
 * refill, so callers never receive a partially mixed buffer with a false flag. */
#include <stddef.h>
#include <stdint.h>
#include <string.h>

#if defined(_WIN32)
#include <windows.h>
#include <bcrypt.h>
#define FOX_EXPORT __declspec(dllexport)
#else
#include <errno.h>
#include <sys/random.h>
#define FOX_EXPORT __attribute__((visibility("default")))
#endif

#if defined(__x86_64__) || defined(__i386__)
#include <cpuid.h>
#define FOX_X86 1
#else
#define FOX_X86 0
#endif

static int os_random(uint8_t *out, uint32_t len)
{
    uint32_t at = 0;
    while (at < len) {
        uint32_t amount = len - at;
        if (amount > 1048576u) amount = 1048576u;
#if defined(_WIN32)
        if (BCryptGenRandom(NULL, out + at, (ULONG)amount,
                            BCRYPT_USE_SYSTEM_PREFERRED_RNG) != 0)
            return 0;
#else
        size_t done = 0;
        while (done < amount) {
            ssize_t n = getrandom(out + at + done, (size_t)(amount - done), 0);
            if (n < 0) {
                if (errno == EINTR) continue;
                return 0;
            }
            if (n == 0) return 0;
            done += (size_t)n;
        }
#endif
        at += amount;
    }
    return 1;
}

FOX_EXPORT int fox_entropy_has_rdrand(void)
{
#if FOX_X86
    unsigned int a, b, c, d;
    if (!__get_cpuid(1, &a, &b, &c, &d)) return 0;
    return (c & bit_RDRND) != 0;
#else
    return 0;
#endif
}

#if FOX_X86
static int rdrand_value(uint64_t *value)
{
#if defined(__x86_64__)
    unsigned char ok;
    __asm__ volatile("rdrand %0; setc %1" : "=r"(*value), "=qm"(ok));
    return ok != 0;
#else
    uint32_t a, b;
    unsigned char ok1, ok2;
    __asm__ volatile("rdrand %0; setc %1" : "=r"(a), "=qm"(ok1));
    __asm__ volatile("rdrand %0; setc %1" : "=r"(b), "=qm"(ok2));
    *value = (uint64_t)a | ((uint64_t)b << 32);
    return ok1 && ok2;
#endif
}
#endif

FOX_EXPORT int fox_entropy_fill(uint8_t *out, uint32_t len, int *hardware_used)
{
    uint32_t at = 0;
    if (!out || !hardware_used || len == 0) return -1;
    *hardware_used = 0;
    if (!os_random(out, len)) return -2;
    if (!fox_entropy_has_rdrand()) return 0;
#if FOX_X86
    while (at < len) {
        uint64_t value = 0;
        int retry;
        uint8_t bytes[8];
        uint32_t i, amount = len - at;
        if (amount > sizeof(bytes)) amount = (uint32_t)sizeof(bytes);
        for (retry = 0; retry < 10; retry++)
            if (rdrand_value(&value)) break;
        if (retry == 10) {
            memset(out, 0, len);
            if (!os_random(out, len)) return -2;
            return 0;
        }
        memcpy(bytes, &value, sizeof(bytes));
        for (i = 0; i < amount; i++) out[at + i] ^= bytes[i];
        memset(bytes, 0, sizeof(bytes));
        value = 0;
        at += amount;
    }
    *hardware_used = 1;
#endif
    return 0;
}
