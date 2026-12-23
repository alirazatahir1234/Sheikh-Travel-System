#!/usr/bin/env python3
"""Urdu narration for the video kit: one mp3 per line through edge-tts, cached by text+voice.

The Pakistani voices (ur-PK-*) often answer "no audio received" at random, so every line is retried many times.
If the main voice still cannot finish every line, the whole video is redone with the fallback voice so that
one video never mixes two voices.  Called by build.mjs with a job file; not meant to be run by hand.
"""
import asyncio
import hashlib
import json
import os
import random
import sys

import edge_tts

job = json.load(open(sys.argv[1], encoding="utf-8"))
cache = job["cache"]
os.makedirs(cache, exist_ok=True)


def target(voice, text):
    key = hashlib.sha1(f"{voice}|{job['rate']}|{job['pitch']}|{text}".encode("utf-8")).hexdigest()[:20]
    return os.path.join(cache, key + ".mp3")


async def one(sem, voice, text, tries):
    out = target(voice, text)
    if os.path.exists(out) and os.path.getsize(out) > 1500:
        return out
    async with sem:
        for _ in range(tries):
            tmp = out + ".part"
            try:
                # a stalled connection would otherwise hang the whole build, so each attempt is capped
                await asyncio.wait_for(edge_tts.Communicate(text, voice, rate=job["rate"], pitch=job["pitch"]).save(tmp), timeout=25)
                if os.path.getsize(tmp) > 1500:
                    os.replace(tmp, out)
                    return out
            except Exception:  # noqa: BLE001 - the service fails in several ways; all of them mean "try again"
                pass
            await asyncio.sleep(1.0 + random.random() * 2.0)
    return None


async def run(voice, tries):
    sem = asyncio.Semaphore(job.get("concurrency", 3))
    return await asyncio.gather(*[one(sem, voice, line["say"], tries) for line in job["lines"]])


voice = job["voice"]
files = asyncio.run(run(voice, job.get("tries", 40)))
if any(f is None for f in files) and job.get("fallback"):
    print(f"voice {voice} could not finish {sum(f is None for f in files)} line(s); using {job['fallback']} for the whole video")
    voice = job["fallback"]
    files = asyncio.run(run(voice, 8))
json.dump({"voice": voice, "files": files}, open(job["out"], "w", encoding="utf-8"))
sys.exit(0 if all(files) else 2)
