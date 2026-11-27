# Stand-in for MicroPython's machine module: Pin and SPI as core/device.py builds them.
import _pybox


class Pin:
    def __init__(self, number):
        self.number = number


class SPI:
    def __init__(self, id, baudrate, polarity, phase, sck, mosi, miso):
        if _pybox.CTL.get("spi_fails"):
            raise OSError(16, "EBUSY")
        print("@@STUB spi %d %d %d %d %d %d %d" % (id, baudrate, polarity, phase, sck.number, mosi.number, miso.number))
