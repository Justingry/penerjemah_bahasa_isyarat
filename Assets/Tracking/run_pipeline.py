"""
=========================================================
BISINDO - INTELLIGENT SIGN LANGUAGE TRANSLATOR
=========================================================

Architecture:
- Camera Manager
- MediaPipe Hand Tracking
- Static Gesture Recognition
- Dynamic Gesture Recognition
- Intelligent Gesture Agent
- Lighting Analysis
- UDP Communication
- AR Hand Registration

Communication:
5052 : JSON hasil interpretasi
5053 : Perintah pembatalan
5054 : Video JPEG lokal

Controls:
Q : Keluar
X : Batalkan gestur

=========================================================
"""

import os
import time

import cv2
import joblib
import mediapipe as mp
import numpy as np

from mediapipe.tasks import python
from mediapipe.tasks.python import vision

# =========================================================
# CAMERA AND COMMUNICATION MODULES
# =========================================================

from camera_manager import CameraManager
from video_sender import VideoSender
from data_sender import DataSender

# =========================================================
# INTELLIGENCE MODULES
# =========================================================

from gesture_detection import Detector

from gesture_utils import (
    MOTION_N_FEATURES,
    N_FEATURES,
    build_frame_state
)

from hand_lightning import LightingAgent


# =========================================================
# FILE CONFIGURATION
# =========================================================

BASE = os.path.dirname(
    os.path.abspath(__file__)
)

MODEL = os.path.join(
    BASE,
    "model",
    "gesture_model.joblib"
)

MOTION_MODEL = os.path.join(
    BASE,
    "model",
    "motion_model.joblib"
)

LANDMARKER = os.path.join(
    BASE,
    "hand_landmarker.task"
)


# =========================================================
# CAMERA CONFIGURATION
# =========================================================

CAMERA_INDEX = 0

CAM_WIDTH = 1280
CAM_HEIGHT = 720
CAM_FPS = 30

PROC_WIDTH = 640
PROC_HEIGHT = 360

STREAM_WIDTH = 960
STREAM_HEIGHT = 540


# =========================================================
# COMMUNICATION CONFIGURATION
# =========================================================

UNITY_HOST = "127.0.0.1"

DATA_PORT = 5052
COMMAND_PORT = 5053
VIDEO_PORT = 5054


# =========================================================
# DISPLAY CONFIGURATION
# =========================================================

STREAM_VIDEO_TO_UNITY = True

DRAW_LANDMARKS_ON_STREAM = True

SHOW_PREVIEW = True

SHOW_DEBUG_INFORMATION = True


# =========================================================
# FEATURE CONFIGURATION
# =========================================================

# Dataset awal direkam menggunakan rasio 4:3.
# Koreksi koordinat Y agar sesuai dengan input 16:9.

FEATURE_Y_SCALE = (
    4.0 * PROC_HEIGHT
) / (
    3.0 * PROC_WIDTH
)


# =========================================================
# MEDIAPIPE CONFIGURATION
# =========================================================

MAX_HANDS = 2

MIN_DETECTION_CONFIDENCE = 0.35

MIN_PRESENCE_CONFIDENCE = 0.35

MIN_TRACKING_CONFIDENCE = 0.35


# =========================================================
# HAND LANDMARK CONNECTIONS
# =========================================================

HAND_CONNECTIONS = [

    # Thumb
    (0, 1),
    (1, 2),
    (2, 3),
    (3, 4),

    # Index finger
    (0, 5),
    (5, 6),
    (6, 7),
    (7, 8),

    # Middle finger
    (5, 9),
    (9, 10),
    (10, 11),
    (11, 12),

    # Ring finger
    (9, 13),
    (13, 14),
    (14, 15),
    (15, 16),

    # Pinky finger
    (13, 17),
    (17, 18),
    (18, 19),
    (19, 20),

    # Palm
    (0, 17)
]


# =========================================================
# MEDIAPIPE ADAPTER
# =========================================================

class _Point:

    __slots__ = ("x", "y", "z")

    def __init__(self, x, y, z):

        self.x = float(x)
        self.y = float(y)
        self.z = float(z)


class _LandmarkListAdapter:

    def __init__(self, landmarks):

        self.landmark = landmarks


class _ClassificationItem:

    def __init__(self, label, score):

        self.label = label
        self.score = float(score)


class _HandednessAdapter:

    def __init__(self, label, score):

        self.classification = [

            _ClassificationItem(
                label,
                score
            )

        ]


# =========================================================
# MODEL LOADING
# =========================================================

def load_static_model():

    if not os.path.exists(MODEL):

        raise FileNotFoundError(
            f"Model statis tidak ditemukan: {MODEL}"
        )

    model = joblib.load(MODEL)

    if model.n_features_in_ != N_FEATURES:

        raise RuntimeError(
            f"Jumlah fitur model tidak sesuai. "
            f"Model: {model.n_features_in_}, "
            f"Program: {N_FEATURES}."
        )

    print("[Static Model] Berhasil dimuat")

    if hasattr(model, "classes_"):

        print(
            "[Static Model] Kelas:",
            list(model.classes_)
        )

    return model


def load_motion_bundle():

    if not os.path.exists(MOTION_MODEL):

        print(
            "[Motion Model] Model gerakan tidak ditemukan."
        )

        print(
            "[Motion Model] Menggunakan mode statis."
        )

        return None

    bundle = joblib.load(MOTION_MODEL)

    if bundle.get("n_features") != MOTION_N_FEATURES:

        print(
            "[Motion Model] Jumlah fitur tidak sesuai."
        )

        print(
            "[Motion Model] Mode gerakan dinonaktifkan."
        )

        return None

    print("[Motion Model] Berhasil dimuat")

    print(
        "[Motion Model] Kelas:",
        bundle["classes"]
    )

    print(
        "[Motion Model] Sequence:",
        bundle["seq_len"]
    )

    print(
        "[Motion Model] Minimum Energy:",
        bundle["min_energy"]
    )

    return bundle


# =========================================================
# HANDEDNESS RESOLUTION
# =========================================================

def resolve_handedness(
    hand_landmarks,
    handedness_list
):

    """
    Mengatasi kondisi ketika dua tangan
    mendapatkan label handedness yang sama.
    """

    resolved = [

        (
            hd[0].category_name,
            float(hd[0].score)
        )

        for hd in handedness_list

    ]

    if (
        len(resolved) == 2
        and len(hand_landmarks) >= 2
        and resolved[0][0] == resolved[1][0]
    ):

        first_x = hand_landmarks[0][0].x
        second_x = hand_landmarks[1][0].x

        if first_x < second_x:

            resolved = [

                ("Right", resolved[0][1]),
                ("Left", resolved[1][1])

            ]

        else:

            resolved = [

                ("Left", resolved[0][1]),
                ("Right", resolved[1][1])

            ]

    return resolved


# =========================================================
# AR HAND REGISTRATION
# =========================================================

def ar_hand_geometry(hand_landmarks):

    """
    Menghitung titik tengah tangan untuk registrasi AR.

    Satu tangan:
    Menggunakan posisi telapak tangan.

    Dua tangan:
    Menggunakan rata-rata posisi kedua telapak.

    Keluaran:
    - hand_pos
    - hand_bounds
    - hand_count
    """

    centers = []

    points = []

    for hand in hand_landmarks or []:

        if len(hand) <= 9:
            continue

        palm = (
            float(hand[9].x),
            float(hand[9].y)
        )

        if not np.isfinite(palm).all():
            continue

        centers.append(palm)

        for point in hand:

            xy = (
                float(point.x),
                float(point.y)
            )

            if np.isfinite(xy).all():

                points.append(xy)

    if not centers:

        return None, None, 0

    center = np.mean(
        centers,
        axis=0
    )

    center = np.clip(
        center,
        0.0,
        1.0
    )

    low = np.min(
        points,
        axis=0
    )

    high = np.max(
        points,
        axis=0
    )

    low = np.clip(
        low,
        0.0,
        1.0
    )

    high = np.clip(
        high,
        0.0,
        1.0
    )

    bounds = np.concatenate(
        (low, high)
    )

    return (

        np.round(center, 4).tolist(),

        np.round(bounds, 4).tolist(),

        len(centers)

    )


# =========================================================
# LANDMARK VISUALIZATION
# =========================================================

def draw_landmarks(frame, landmarks):

    """
    Menampilkan garis hijau dan titik merah
    pada tangan yang terdeteksi.
    """

    h, w = frame.shape[:2]

    for a, b in HAND_CONNECTIONS:

        p1 = landmarks[a]
        p2 = landmarks[b]

        x1 = int(p1.x * w)
        y1 = int(p1.y * h)

        x2 = int(p2.x * w)
        y2 = int(p2.y * h)

        cv2.line(
            frame,
            (x1, y1),
            (x2, y2),
            (0, 255, 0),
            2
        )

    for point in landmarks:

        x = int(point.x * w)
        y = int(point.y * h)

        cv2.circle(
            frame,
            (x, y),
            4,
            (0, 0, 255),
            -1
        )


# =========================================================
# LANDMARK PROCESSING
# =========================================================

def process_landmarks(result, display):

    compat_landmarks = None

    compat_handedness = None

    hand_pos = None

    hand_bounds = None

    hand_count = 0

    if (
        result.hand_landmarks
        and result.handedness
    ):

        resolved = resolve_handedness(

            result.hand_landmarks,

            result.handedness

        )

        compat_landmarks = []

        compat_handedness = []

        (
            hand_pos,
            hand_bounds,
            hand_count
        ) = ar_hand_geometry(
            result.hand_landmarks
        )

        for raw_lm, (label, score) in zip(

            result.hand_landmarks,

            resolved

        ):

            if (
                display is not None
                and DRAW_LANDMARKS_ON_STREAM
            ):

                draw_landmarks(
                    display,
                    raw_lm
                )

            scaled_landmarks = [

                _Point(

                    point.x,

                    point.y * FEATURE_Y_SCALE,

                    point.z

                )

                for point in raw_lm

            ]

            compat_landmarks.append(

                _LandmarkListAdapter(
                    scaled_landmarks
                )

            )

            compat_handedness.append(

                _HandednessAdapter(
                    label,
                    score
                )

            )

    return (

        compat_landmarks,

        compat_handedness,

        hand_pos,

        hand_bounds,

        hand_count

    )


# =========================================================
# MEDIAPIPE INITIALIZATION
# =========================================================

def create_hand_options():

    if not os.path.exists(LANDMARKER):

        raise FileNotFoundError(
            f"File MediaPipe tidak ditemukan: "
            f"{LANDMARKER}"
        )

    options = vision.HandLandmarkerOptions(

        base_options=python.BaseOptions(

            model_asset_path=LANDMARKER

        ),

        running_mode=vision.RunningMode.VIDEO,

        num_hands=MAX_HANDS,

        min_hand_detection_confidence=(
            MIN_DETECTION_CONFIDENCE
        ),

        min_hand_presence_confidence=(
            MIN_PRESENCE_CONFIDENCE
        ),

        min_tracking_confidence=(
            MIN_TRACKING_CONFIDENCE
        )

    )

    return options


# =========================================================
# DEBUG PREVIEW
# =========================================================

def draw_debug_information(
    display,
    detector,
    output,
    lighting,
    hand_count
):

    active_mode = detector.mode

    static_raw = detector.static_raw

    motion_raw = detector.motion_raw

    displacement = detector.disp

    span = detector.span

    energy = detector.energy

    lines = [

        (
            f"Mode: {active_mode} | "
            f"Status: {output.get('status', '-')} | "
            f"Label: {output.get('label', '-')}"
        ),

        (
            f"Tangan: {hand_count} | "
            f"Cahaya: {lighting.get('state', '-')}"
        ),

        (
            f"Statis: {static_raw} | "
            f"Gerakan: {motion_raw}"
        ),

        (
            f"Confidence: "
            f"{output.get('confidence', 0.0):.3f} | "
            f"Margin: "
            f"{output.get('margin', 0.0):.3f}"
        ),

        (
            f"Disp: {displacement:.2f} | "
            f"Span: {span:.2f} | "
            f"Energy: {energy:.2f}"
        ),

        str(output.get("message", "")),

        (
            "Saran: Gunakan input manual"
            if output.get("suggest_fallback")
            else ""
        )

    ]

    for i, text in enumerate(lines):

        if not text:
            continue

        cv2.putText(

            display,

            text,

            (10, 28 + 25 * i),

            cv2.FONT_HERSHEY_SIMPLEX,

            0.52,

            (0, 255, 0),

            2

        )


# =========================================================
# SYSTEM INFORMATION
# =========================================================

def print_system_information():

    print()

    print("=" * 60)

    print("BISINDO - INTELLIGENT TRACKING SYSTEM")

    print("=" * 60)

    print("[SYSTEM] Camera Manager     : ACTIVE")

    print("[SYSTEM] MediaPipe          : ACTIVE")

    print("[SYSTEM] Gesture Agent      : ACTIVE")

    print("[SYSTEM] Lighting Agent     : ACTIVE")

    print("[SYSTEM] AR Center          : ACTIVE")

    print("[SYSTEM] Maximum Hands      : 2")

    print("-" * 60)

    print(f"[UDP] Data Output           : {DATA_PORT}")

    print(f"[UDP] Command Input         : {COMMAND_PORT}")

    print(f"[UDP] Video Output          : {VIDEO_PORT}")

    print("-" * 60)

    print("[CONTROL] Q      : Keluar")

    print("[CONTROL] X      : Batalkan gestur")

    print("[CONTROL] Ctrl+C : Hentikan pipeline")

    print("=" * 60)

    print()


# =========================================================
# MAIN PIPELINE
# =========================================================

def main():

    print()

    print("[SYSTEM] Initializing BISINDO...")

    print(f"[SYSTEM] File: {__file__}")

    # -----------------------------------------------------
    # 1. LOAD AI MODELS
    # -----------------------------------------------------

    model = load_static_model()

    motion_bundle = load_motion_bundle()

    detector = Detector(
        model,
        motion_bundle
    )

    # -----------------------------------------------------
    # 2. INITIALIZE LIGHTING AGENT
    # -----------------------------------------------------

    light_agent = LightingAgent()

    # -----------------------------------------------------
    # 3. INITIALIZE MEDIAPIPE OPTIONS
    # -----------------------------------------------------

    options = create_hand_options()

    # -----------------------------------------------------
    # 4. INITIALIZE RESOURCES
    # -----------------------------------------------------

    camera = None

    video_sender = None

    data_sender = None

    last_ts_ms = 0

    last_ar_hand_count = -1

    try:

        # -------------------------------------------------
        # CAMERA MANAGER
        # -------------------------------------------------

        camera = CameraManager(

            index=CAMERA_INDEX,

            width=CAM_WIDTH,

            height=CAM_HEIGHT,

            fps=CAM_FPS,

            mirror=True

        )

        camera.open()

        # -------------------------------------------------
        # VIDEO COMMUNICATION
        # -------------------------------------------------

        video_sender = VideoSender(

            host=UNITY_HOST,

            port=VIDEO_PORT,

            enabled=STREAM_VIDEO_TO_UNITY

        )

        # -------------------------------------------------
        # DATA COMMUNICATION
        # -------------------------------------------------

        data_sender = DataSender(

            host=UNITY_HOST,

            output_port=DATA_PORT,

            command_port=COMMAND_PORT

        )

        print_system_information()

        # -------------------------------------------------
        # MEDIAPIPE HAND LANDMARKER
        # -------------------------------------------------

        with vision.HandLandmarker.create_from_options(
            options
        ) as hands:

            print("[SYSTEM] Pipeline berhasil dijalankan.")

            while True:

                # =========================================
                # A. READ CAMERA
                # =========================================

                success, frame = camera.read()

                if not success:
                    continue

                # CameraManager sudah melakukan
                # mirror dan koreksi rasio 16:9.

                # =========================================
                # B. PREPROCESSING
                # =========================================

                proc = cv2.resize(

                    frame,

                    (PROC_WIDTH, PROC_HEIGHT)

                )

                # =========================================
                # C. LIGHTING ANALYSIS
                # =========================================

                lighting = light_agent.update(proc)

                # =========================================
                # D. BGR TO RGB
                # =========================================

                rgb = cv2.cvtColor(

                    proc,

                    cv2.COLOR_BGR2RGB

                )

                rgb = np.ascontiguousarray(rgb)

                mp_image = mp.Image(

                    image_format=mp.ImageFormat.SRGB,

                    data=rgb

                )

                # =========================================
                # E. TIMESTAMP
                # =========================================

                now = time.monotonic()

                timestamp_ms = max(

                    last_ts_ms + 1,

                    int(now * 1000)

                )

                last_ts_ms = timestamp_ms

                # =========================================
                # F. HAND TRACKING
                # =========================================

                result = hands.detect_for_video(

                    mp_image,

                    timestamp_ms

                )

                # =========================================
                # G. PREPARE VIDEO DISPLAY
                # =========================================

                display = None

                if STREAM_VIDEO_TO_UNITY or SHOW_PREVIEW:

                    display = cv2.resize(

                        frame,

                        (STREAM_WIDTH, STREAM_HEIGHT)

                    )

                # =========================================
                # H. LANDMARK PROCESSING
                # =========================================

                (

                    compat_landmarks,

                    compat_handedness,

                    hand_pos,

                    hand_bounds,

                    hand_count

                ) = process_landmarks(

                    result,

                    display

                )

                # =========================================
                # I. VIDEO OUTPUT
                # =========================================

                if STREAM_VIDEO_TO_UNITY:

                    video_sender.send(display)

                # =========================================
                # J. FEATURE EXTRACTION
                # =========================================

                (

                    vec,

                    hand_score,

                    frame_state

                ) = build_frame_state(

                    compat_landmarks,

                    compat_handedness

                )

                # =========================================
                # K. RECEIVE COMMAND
                # =========================================

                command = data_sender.receive_command()

                if command == "CANCEL":

                    detector.cancel()

                    print(
                        "[COMMAND] Gestur dibatalkan."
                    )

                # =========================================
                # L. INTELLIGENT DECISION
                # =========================================

                output = detector.step(

                    frame_state,

                    hand_score,

                    lighting["state"],

                    now

                )

                # =========================================
                # M. BUILD INTERPRETATION PACKET
                # =========================================

                output["lighting"] = lighting

                output["hand_pos"] = hand_pos

                output["hand_bounds"] = hand_bounds

                output["hand_count"] = hand_count

                # =========================================
                # N. AR DEBUG INFORMATION
                # =========================================

                if hand_count != last_ar_hand_count:

                    print(

                        f"[AR_CENTER] "

                        f"Tangan={hand_count} "

                        f"Center={hand_pos}",

                        flush=True

                    )

                    last_ar_hand_count = hand_count

                # =========================================
                # O. CONFIRMED GESTURE INFORMATION
                # =========================================

                if output.get("new_label", False):

                    label = output.get("label", "")

                    confidence = float(

                        output.get("confidence", 0.0)

                    )

                    print(

                        f"[CONFIRMED] {label} "

                        f"| Confidence: "

                        f"{confidence * 100:.1f}%"

                    )

                # =========================================
                # P. SEND JSON DATA
                # =========================================

                data_sender.send(output)

                # =========================================
                # Q. LOCAL CAMERA PREVIEW
                # =========================================

                if SHOW_PREVIEW and display is not None:

                    if SHOW_DEBUG_INFORMATION:

                        draw_debug_information(

                            display,

                            detector,

                            output,

                            lighting,

                            hand_count

                        )

                    cv2.imshow(

                        "BISINDO - Intelligent Tracking",

                        display

                    )

                    key = cv2.waitKey(1) & 0xFF

                    # Keluar
                    if key == ord("q"):
                        break

                    # Batalkan gestur
                    if key == ord("x"):

                        detector.cancel()

                        print(
                            "[COMMAND] Gestur dibatalkan."
                        )

    # =====================================================
    # PROGRAM TERMINATION
    # =====================================================

    except KeyboardInterrupt:

        print()

        print("[SYSTEM] Pipeline dihentikan pengguna.")

    finally:

        print()

        print("[SYSTEM] Menutup seluruh modul...")

        if camera is not None:

            camera.release()

        if video_sender is not None:

            video_sender.close()

        if data_sender is not None:

            data_sender.close()

        cv2.destroyAllWindows()

        print("[SYSTEM] Seluruh modul ditutup.")

        print("[SYSTEM] BISINDO selesai.")


# =========================================================
# PROGRAM ENTRY POINT
# =========================================================

if __name__ == "__main__":

    main()