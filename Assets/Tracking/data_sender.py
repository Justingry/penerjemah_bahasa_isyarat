"""
DATA SENDER

Mengelola komunikasi hasil interpretasi AI.

Port 5052:
Mengirim hasil interpretasi dalam format JSON.

Port 5053:
Menerima perintah pembatalan.
"""

import json
import socket


class DataSender:

    def __init__(
        self,
        host="127.0.0.1",
        output_port=5052,
        command_port=5053
    ):

        self.output_address = (
            host,
            output_port
        )

        self.command_address = (
            "127.0.0.1",
            command_port
        )

        self.tx = socket.socket(
            socket.AF_INET,
            socket.SOCK_DGRAM
        )

        self.rx = socket.socket(
            socket.AF_INET,
            socket.SOCK_DGRAM
        )

        self.packets_sent = 0

        try:

            self.rx.bind(
                self.command_address
            )

            self.rx.setblocking(False)

        except OSError as error:

            print(
                f"[DataSender] Port perintah gagal: {error}"
            )

            self.rx.close()

            self.rx = None

        print(
            f"[DataSender] Output JSON: {output_port}"
        )

        print(
            f"[DataSender] Input Command: {command_port}"
        )

    def send(self, packet):

        try:

            payload = json.dumps(
                packet
            ).encode("utf-8")

            self.tx.sendto(
                payload,
                self.output_address
            )

            self.packets_sent += 1

            return True

        except (OSError, TypeError, ValueError) as error:

            print(
                f"[DataSender] Gagal mengirim: {error}"
            )

            return False

    def receive_command(self):

        if self.rx is None:
            return None

        try:

            data, _ = self.rx.recvfrom(1024)

            command = (
                data.decode("utf-8", errors="ignore")
                .strip()
                .upper()
            )

            if command == "CANCEL":
                return command

        except (
            BlockingIOError,
            ConnectionResetError
        ):

            return None

        return None

    def close(self):

        self.tx.close()

        if self.rx is not None:

            self.rx.close()

        print(
            "[DataSender] Total paket terkirim:",
            self.packets_sent
        )