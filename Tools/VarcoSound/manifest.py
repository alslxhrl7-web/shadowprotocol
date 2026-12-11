# -*- coding: utf-8 -*-
"""VARCO Sound로 뽑은 소리 목록(2026-12-11). 생성한 순서 그대로다(내려받은 파일을 이 순서로 묶는다).
kind: loop(이어지는 반복) / alarm(주기가 있는 반복) / shot(한 번 나는 소리) / steps(여러 번 나는 소리를 낱개로) / music
"""
SFX = [
    # (게임 파일 이름, 종류, 최대 길이(초), 쓰이는 곳, VARCO 프롬프트)
    ("amb_harbor_night", "loop", 12, "부두 환경음(물결 · 바람 · 멀리 항만 기계)", ""),
    ("amb_yard_night", "loop", 12, "컨테이너 야드 환경음", ""),
    ("amb_warehouse", "loop", 12, "창고 홀 환경음(큰 실내의 웅웅거림)", "Ten seconds of continuous steady ambience inside a huge empty industrial warehouse at night: low ventilation rumble, faint fluorescent light buzz, soft air movement in a large reverberant hall, constant level, no distinct events, loopable background room tone"),
    ("amb_server_room", "loop", 12, "서버실 · 금고 환경음(팬 · 전자음)", ""),
    ("alarm_klaxon", "alarm", 8, "탈출 단계 경보 버저", ""),
    ("bike_idle", "loop", 9, "마더의 오토바이 공회전(탈출 지점)", ""),
    ("bike_leave", "shot", 8, "결말: 오토바이가 떠나는 소리", ""),
    ("takedown", "shot", 1.6, "뒤에서 제압", ""),
    ("body_fall", "shot", 1.6, "경비가 쓰러지는 소리", ""),
    ("blade_swing", "shot", 0.7, "칼 휘두르기", ""),
    ("hit_impact", "shot", 0.8, "타격", ""),
    ("block_clang", "shot", 1.0, "막기", ""),
    ("roll_cloth", "shot", 1.2, "구르기", ""),
    ("vault_land", "shot", 0.9, "뛰어넘고 착지", ""),
    ("vault_door", "shot", 4.5, "금고 문이 열리는 소리", "A heavy steel vault door unlocking with a deep clunk of bolts and slowly swinging open with a low metal groan"),
    ("keypad_press", "shot", 0.4, "키패드 숫자 누르기", "A single short electronic beep of a security keypad button press"),
    ("keypad_ok", "shot", 2.0, "키패드 정답", "Security keypad access granted: two-tone rising electronic confirmation beep and a door lock click"),
    ("keypad_error", "shot", 1.5, "키패드 오답", "Security keypad access denied: low harsh double error buzz"),
    ("radio_chatter", "shot", 3.5, "경비 무전", "Walkie-talkie radio burst: static crackle, a short unintelligible garbled voice transmission, ending with a squelch click"),
    ("step_boot_concrete", "steps", 0.5, "발소리: 콘크리트(창고)", "A single quiet footstep of a tactical boot on a concrete floor, close up, dry"),
    ("step_metal_grate", "steps", 0.6, "발소리: 금속 격자(난간 통로)", "A single footstep of a boot on a metal grate catwalk, light metallic clank"),
    ("step_asphalt", "steps", 0.5, "발소리: 아스팔트(부두 · 야드)", "A single footstep of a boot on rough gritty asphalt, close up"),
    ("slide_concrete", "shot", 1.4, "슬라이딩", "A person sliding across a smooth concrete floor on their side, fabric scraping, about one second"),
    ("drag_body", "loop", 6, "기절한 경비 끌기", "Dragging a heavy limp body across a concrete floor, continuous fabric scraping and shuffling steps"),
    ("laser_hum", "loop", 8, "레이저 발생기", "Thin high-pitched electrical hum of a security laser tripwire emitter, steady, constant"),
    ("breaker_off", "shot", 4.0, "배전반 차단", "A large electrical breaker switch thrown with a heavy clack, followed by machinery powering down with a descending hum"),
    ("gate_creak", "shot", 4.5, "야드 철문이 바람에 삐걱", "A rusty chain-link metal gate creaking slowly in the wind"),
    ("ghost_vision", "shot", 2.0, "고스트 비전 켜기", "Tactical night vision goggles powering on, short rising electronic sweep with soft digital chirp"),
    ("ship_horn_far", "shot", 9, "멀리서 뱃고동(부두)", "A very distant cargo ship horn across a harbor at night, low and long, with echo"),
    ("crane_creak", "shot", 8, "크레인 철골이 삐걱(부두)", "A huge harbor gantry crane steel structure creaking and groaning slowly in the wind, distant"),
    ("paper_take", "shot", 2.0, "쪽지 · 서류 집기", "Pulling a thin stack of paper documents out of a metal file drawer, paper rustle"),
    ("ui_confirm", "shot", 0.5, "메뉴 확인", "Short low dark tactical user interface confirm click, subtle, digital"),
    ("ui_select", "shot", 0.3, "메뉴 항목에 마우스 올림", "Very short soft digital tick for a menu selection hover, dark tactical interface"),
    ("achievement", "shot", 2.5, "도전 과제 달성", "Short subdued achievement unlocked chime, dark sci-fi tactical interface, two soft notes"),
]
MUSIC = [
    ("music_stealth", "잠입(평상시) 음악", "Harbor of shadows"),
    ("music_escape", "발각 · 탈출 음악", "Chase the shadows"),
    ("music_title", "제목 · 브리핑 화면 음악", "Lonely harbor shadows"),
    ("music_tension", "의심 · 수색 음악", "Silent pursuit rising tension"),
    ("music_ending", "결말 음악", "Dawn at the harbor"),
]
# 장면별 듣기 순서
SCENES = [
    ("제목 · 브리핑 화면", "music_title", ["ui_select", "ui_confirm"]),
    ("1장 · 서쪽 부두(시작 지점)", "amb_harbor_night", ["step_asphalt", "ship_horn_far", "crane_creak", "music_stealth"]),
    ("2장 · 컨테이너 야드", "amb_yard_night", ["step_asphalt", "gate_creak", "radio_chatter", "ghost_vision"]),
    ("3장 · 창고 홀 잠입", "amb_warehouse", ["step_boot_concrete", "step_metal_grate", "slide_concrete", "vault_land", "takedown", "body_fall", "drag_body", "music_tension"]),
    ("4장 · 배전반과 키패드", "amb_warehouse", ["breaker_off", "paper_take", "keypad_press", "keypad_error", "keypad_ok"]),
    ("5장 · 서버실과 금고", "amb_server_room", ["laser_hum", "vault_door"]),
    ("6장 · 들켰을 때의 전투", "amb_warehouse", ["blade_swing", "hit_impact", "block_clang", "roll_cloth", "body_fall"]),
    ("7장 · 탈출", "alarm_klaxon", ["music_escape", "bike_idle", "bike_leave"]),
    ("결말", "music_ending", ["achievement"]),
]
