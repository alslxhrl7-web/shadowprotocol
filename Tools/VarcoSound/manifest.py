# -*- coding: utf-8 -*-
"""VARCO Sound 소리 목록 2차(2026-12-19, 사용자 "하나도 안 어울린다, 새로 만들어놔" · "바르코 사운드에서 만들어").
1차와 다른 점: 모든 설명문에 같은 결(F)을 붙인다 = 실사 영화 폴리 녹음, 어둡고 둔탁하게, 음악 · 전자음 · 사람 목소리 없음.
무전은 말소리 없이 송신 딸깍만. 발소리 · 타격 등 예전에 합성음이던 11가지도 같은 결로 새로 만든다.
kind: loop / alarm / shot / steps / music
"""
F = " Realistic cinematic film foley, close microphone, dark and muted, natural room, no music, no voice, no electronic synth."
A = " Realistic location recording, dark and calm, constant level, seamless loopable background, no music, no voices, no sudden events."
SFX = [
    ("amb_harbor_night", "loop", 12, "부두 환경음", "Quiet industrial harbor at night: small waves gently lapping against a concrete quay, low distant ship engine rumble, soft cold wind." + A),
    ("amb_yard_night", "loop", 12, "컨테이너 야드 환경음", "Empty shipping container yard at night: low soft wind passing between steel containers, very faint distant city rumble." + A),
    ("amb_warehouse", "loop", 12, "창고 홀 환경음", "Inside a huge empty warehouse at night: deep low ventilation rumble, soft air movement in a large reverberant hall." + A),
    ("amb_server_room", "loop", 12, "서버실 환경음", "Inside a small server room: many cooling fans blending into a smooth low airflow, soft low electrical hum." + A),
    ("alarm_klaxon", "alarm", 8, "탈출 단계 경보", "Old factory evacuation horn, deep hoarse mechanical klaxon blaring in slow steady pulses, heard from across a huge echoing warehouse, muffled, low pitch. Realistic recording, no music, no voice."),
    ("bike_idle", "loop", 9, "오토바이 공회전", "Small 125cc delivery motorcycle idling steadily, warm low single cylinder engine putter, close, outdoors at night, constant. Realistic recording, no music, no voice."),
    ("bike_leave", "shot", 8, "결말: 오토바이가 떠남", "Small delivery motorcycle revs gently, shifts gears and rides away into the distance at night, engine fading out. Realistic recording, no music, no voice."),
    ("takedown", "shot", 1.6, "뒤에서 제압", "Silent stealth takedown: quick jacket fabric grab, short body struggle rustle, one soft dull thump." + F),
    ("body_fall", "shot", 1.6, "경비가 쓰러짐", "A heavy person in tactical gear collapses onto a concrete floor, one deep soft body thud with a little cloth and gear rattle." + F),
    ("blade_swing", "shot", 0.7, "칼 휘두르기", "A short knife slashes quickly through the air, one soft low airy swoosh, subtle sleeve cloth movement." + F),
    ("hit_impact", "shot", 0.8, "타격", "One hard punch landing on a padded vest, short deep meaty thud, weighty." + F),
    ("block_clang", "shot", 1.0, "막기", "A steel baton struck hard and blocked by a thick knife blade, one short heavy solid metal clack, low pitch, little ringing." + F),
    ("roll_cloth", "shot", 1.2, "구르기", "A person doing a fast combat roll on a concrete floor, jacket fabric rustle and soft shoulder thump." + F),
    ("vault_land", "shot", 0.9, "뛰어넘고 착지", "A person lands from a low wall onto concrete in rubber soled boots, one soft weighty double thud with cloth movement." + F),
    ("vault_door", "shot", 4.5, "금고 문", "Heavy bank vault door: thick steel bolts slide back with a deep clunk, then the massive door slowly swings open with a low groan." + F),
    ("keypad_press", "shot", 0.4, "키패드 숫자", "One press of a worn rubber door keypad button, small dull plastic click, very short." + F),
    ("keypad_ok", "shot", 2.0, "키패드 정답", "A door lock releases: electromagnetic bolt retracts with a solid dull clunk and the metal door loosens in its frame." + F),
    ("keypad_error", "shot", 1.5, "키패드 오답", "An old door entry panel rejects a code: one short low muffled buzzer, worn small speaker, low pitch. Realistic recording, no music, no voice."),
    ("radio_click", "shot", 0.5, "무전 송신 딸깍(말소리 없음)", "One push-to-talk button click of a handheld radio followed by a tiny soft burst of static, very short, no voice, no speech, no beep. Realistic close recording."),
    ("step_boot_concrete", "steps", 0.5, "발소리: 콘크리트", "Slow quiet walking footsteps of soft rubber soled boots on a smooth concrete floor, dull and low, each step separate." + F),
    ("step_metal_grate", "steps", 0.6, "발소리: 철제 통로", "Slow careful footsteps of rubber soled boots on a steel grating catwalk, dull low metallic thunk, each step separate, little ringing." + F),
    ("step_asphalt", "steps", 0.5, "발소리: 아스팔트", "Slow quiet walking footsteps of boots on rough wet asphalt with a little grit, each step separate." + F),
    ("slide_concrete", "shot", 1.4, "슬라이딩", "A person slides low across a concrete floor, heavy fabric and boot sole scraping, about one second, then stops." + F),
    ("drag_body", "loop", 6, "기절체 끌기", "Dragging a heavy limp body slowly across a concrete floor, continuous dull fabric scraping." + F),
    ("laser_hum", "loop", 8, "레이저 발생기", "Low steady electrical transformer hum of a small wall mounted device, soft 60 hertz buzz, constant. Realistic recording, no music, no voice, no high pitch."),
    ("breaker_off", "shot", 4.0, "배전반 차단", "A large industrial breaker lever is pulled down with a heavy metal clunk, the electrical hum dies away and the room goes quiet." + F),
    ("gate_creak", "shot", 4.5, "철문 삐걱", "A heavy rusty steel gate slowly creaking on its hinge in the wind, low pitch, distant, outdoors at night. Realistic recording, no music, no voice."),
    ("ship_horn_far", "shot", 9, "먼 뱃고동", "One very distant cargo ship horn across a foggy harbor at night, very deep, long and soft with a wide echo. Realistic recording, no music, no voice."),
    ("crane_creak", "shot", 8, "크레인 철골", "A huge harbor crane steel structure groaning slowly in the wind at night, deep low metal moan, far away. Realistic recording, no music, no voice."),
    ("paper_take", "shot", 2.0, "쪽지 집기", "Picking up a few sheets of paper from a metal desk and unfolding them, soft paper rustle." + F),
    ("whistle", "shot", 1.2, "휘파람(경비 부르기)", "A man whistles softly with his lips once, two short quiet notes, breathy and natural, in a large empty warehouse. Realistic recording, no music, no speech."),
    ("pistol_shot", "shot", 1.8, "권총 한 발(가까이)", "Exactly one single shot of a semi automatic 9mm service pistol in a large concrete warehouse: sharp dry crack, short punchy low body, quick slide action click, natural echo fading out. One shot only, not a machine gun, no burst. Realistic recording, no music, no voice."),
    ("pistol_shot_b", "shot", 1.8, "권총 한 발(다른 녹음)", "A lone police handgun fired one time indoors, heard from ten meters away: one heavy snappy bang with a solid low thump, then warehouse reverb tail and silence. Only one gunshot, no automatic fire. Realistic recording, no music, no voice."),
    ("shell_drop", "shot", 1.2, "탄피 떨어짐", "One single small brass 9mm bullet casing falls on a concrete floor, bounces two or three times with tiny dull metallic ticks and rolls to a stop, quiet." + F),
    ("pistol_draw", "shot", 1.0, "권총 뽑기", "A pistol is pulled out of a stiff plastic duty holster: retention snap, short dull plastic and nylon scrape." + F),
    ("bottle_break", "shot", 1.4, "병 깨짐", "One glass bottle smashes on a concrete floor, short shatter with a few small pieces scattering, in a large hall." + F),
    ("can_land", "shot", 1.4, "깡통 떨어짐", "One empty metal can drops on a concrete floor, bounces twice and stops, dull tin sound, in a large hall." + F),
    ("pickup", "shot", 0.7, "물건 줍기", "Quickly picking up a small object and putting it in a jacket pocket, soft short cloth sound." + F),
    ("throw_whoosh", "shot", 0.7, "던지기", "A person throws a small object, one quick sleeve movement and a soft low air swish." + F),
    ("ui_confirm", "shot", 0.5, "메뉴 확인", "One soft low wooden knock for a menu button, muted, very short, dry, warm. No beep, no voice, no music."),
    ("ui_select", "shot", 0.3, "메뉴 항목 올림", "One tiny soft felt tap for a menu hover, very quiet, very short, dry, low. No beep, no voice, no music."),
    ("achievement", "shot", 3.0, "도전 과제 달성", "Two soft low felt piano notes rising gently with a long dark reverb tail, quiet and serious. No drums, no voice."),
    ("checkpoint", "shot", 2.0, "체크포인트", "One soft low felt piano note with a dark warm reverb tail, quiet, short. No drums, no voice."),
    ("data_secured", "shot", 3.0, "기록 확보", "A short low cinematic swell with one soft deep piano note, restrained and satisfying, dark. No drums, no voice."),
    ("sting_win", "shot", 6.0, "임무 성공", "A calm cinematic resolution: warm low strings swell and two soft piano notes, quiet relief, dark. No drums, no voice."),
    ("sting_fail", "shot", 5.0, "임무 실패", "A short cinematic failure cue: one deep low boom and dark low strings sinking slowly into silence. No voice."),
    ("guard_suspicious", "shot", 1.8, "경비 의심", "A very short quiet suspense cue: low double bass pluck with a tense muted string swell, dark stealth film. No voice, no beep."),
    ("guard_alert", "shot", 2.0, "경비 발각", "A short sharp suspense hit: deep low drum impact with a dark low brass stab, stealth film discovery moment. No voice, no siren, no beep."),
    ("ghost_vision", "shot", 2.0, "고스트 비전 켜기", "A soft low breathy whoosh swelling in as hearing becomes muffled and focused, deep subtle heartbeat thump at the end, dark cinematic. No beep, no voice, no melody."),
]
M = " Instrumental only, no vocals, seamless game background loop, steady volume."
MUSIC = [
    ("music_stealth", "잠입(평상시) 음악", "Minimal dark stealth ambient score in D minor, 60 BPM. Deep low drone, sparse muted felt piano notes, slow soft heartbeat pulse, lots of silence, cold empty harbor warehouse at night. No drums, no melody hook, no bright synths." + M),
    ("music_tension", "의심 · 수색 음악", "Tense stealth suspense score in D minor, 80 BPM. Quiet pulsing low cello ostinato, soft string tremolo, muted low tom hits, sparse felt piano, someone is searching in the dark. Restrained, no bright synths, no big drops." + M),
    ("music_escape", "발각 · 탈출 음악", "Urgent cinematic escape score in D minor, 120 BPM. Driving low cellos and double bass, heavy deep taiko and tom drums, dark low brass, gritty and realistic thriller film. No EDM, no bright synths, no guitar." + M),
    ("music_title", "제목 · 브리핑 음악", "Slow lonely title theme in D minor, 60 BPM. Solo felt piano playing a simple sad melody over deep low strings, faint cold air texture, night harbor, mystery noir film. No drums." + M),
    ("music_ending", "결말 음악", "Quiet bittersweet ending theme, starts in D minor and resolves to F major, 60 BPM. Solo felt piano with warm slow strings, dawn after a long night, restrained and human. No drums." + M),
]
SCENES = [
    ("제목 · 브리핑 화면", "music_title", ["ui_select", "ui_confirm"]),
    ("1장 · 서쪽 부두", "amb_harbor_night", ["step_asphalt", "ship_horn_far", "crane_creak", "music_stealth"]),
    ("2장 · 컨테이너 야드", "amb_yard_night", ["step_asphalt", "gate_creak", "radio_click", "ghost_vision", "whistle"]),
    ("3장 · 창고 홀 잠입", "amb_warehouse", ["step_boot_concrete", "step_metal_grate", "slide_concrete", "vault_land", "takedown", "body_fall", "drag_body", "guard_suspicious", "music_tension"]),
    ("4장 · 배전반과 키패드", "amb_warehouse", ["breaker_off", "paper_take", "keypad_press", "keypad_error", "keypad_ok", "checkpoint"]),
    ("5장 · 서버실과 금고", "amb_server_room", ["laser_hum", "vault_door", "data_secured"]),
    ("6장 · 들켰을 때의 전투", "amb_warehouse", ["guard_alert", "blade_swing", "hit_impact", "block_clang", "pistol_draw", "pistol_shot", "shell_drop", "roll_cloth", "body_fall"]),
    ("7장 · 탈출", "alarm_klaxon", ["music_escape", "bike_idle", "bike_leave", "sting_win"]),
    ("결말 · 실패", "music_ending", ["achievement", "sting_fail"]),
]
