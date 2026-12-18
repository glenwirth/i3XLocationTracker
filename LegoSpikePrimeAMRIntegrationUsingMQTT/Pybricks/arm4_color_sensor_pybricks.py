# DistanceSensorAMR - Pybricks version
# Converted from the LEGO SPIKE Prime (spike / hub API) program DistanceSensorAMR.llsp.
#
# Hardware (unchanged from the original):
#   A: UART backpack (115200 baud) that relays position JSON over MQTT
#   C: left drive motor      E: right drive motor
#   D: color sensor (line following)
#   F: distance (ultrasonic) sensor
#
# Run with Pybricks firmware (https://code.pybricks.com).

from pybricks.hubs import PrimeHub
from pybricks.pupdevices import Motor, ColorSensor, UltrasonicSensor
from pybricks.iodevices import UARTDevice
from pybricks.parameters import Port, Direction, Color, Icon
from pybricks.tools import wait, StopWatch
from umath import pi, sin, cos, radians

# ---------------------------------------------------------------- objects
prhub = PrimeHub()
# The left motor is mounted mirrored, so "forward" is counterclockwise.
# (SPIKE's MotorPair did this implicitly; the old odometry negated the left ticks.)
left_motor = Motor(Port.C, Direction.COUNTERCLOCKWISE)
right_motor = Motor(Port.E)
color_sensor = ColorSensor(Port.D)
distance_sensor = UltrasonicSensor(Port.F)

# ---------------------------------------------------------------- state
prev_ticks_left = 0.0
prev_ticks_right = 0.0
new_x = 30.0
new_y = 30.0
angle = 0.0
degrees = 0.0
initial_degrees = 90
d_center = 0.0
max_speed = 20          # percent, as in the SPIKE program
drive_speed = 0         # replaces MotorPair.set_default_speed()

# SPIKE speed percent -> deg/s. A SPIKE Prime medium motor tops out near 1000 deg/s.
DPS_PER_PERCENT = 10


# ---------------------------------------------------------------- backpack (UART)
def startbackpack():
    uart = UARTDevice(Port.A, baudrate=115200, timeout=None)
    wait(100)
    uart.clear()
    return uart


def clean(text):
    # cleans text to send out (same escapes as the original)
    text = text.replace("'", "\'")
    text = text.replace('"', '\"')
    text = text.replace("\r\n", "\\r\\n")
    text = text.replace("\r", "\\r")
    text = text.replace('\n', '\\n')
    return text


def EOL(response):
    return ('===' in response) or ('>>>' in response) or ('...' in response)


def read():
    # reads the UART buffer until empty
    response = ''
    while True:
        wait(10)
        n = bp.waiting()
        if n == 0:
            break
        reply = bp.read(n)
        try:
            response += reply.decode()
        except Exception:
            response += 'ERR: ' + str(reply)
    return response


def read_wait(t0):
    response = ''
    timer = StopWatch()
    while timer.time() < t0:
        response += read()
        if EOL(response):
            return response
        wait(10)
    return response


def upload(text):
    # uploads string in 15-character chunks
    reply = ''
    n = 15
    for i in range(0, len(text), n):
        bp.write(text[i:i + n].encode())
        reply += read()
    return reply


def ask(text):
    text = text.split('\r\n')[0]  # assume single line
    response = upload(clean(text) + '\r\n')
    return response.replace('>>>', '')


# ---------------------------------------------------------------- minimal JSON helpers
# Pybricks firmware has no json/ujson module, so build and parse by hand.
def json_field(text, key):
    """Return the value of the first "key": ... in text (str for strings, float
    for numbers). Raises ValueError if the key is missing."""
    k = text.find('"' + key + '"')
    if k < 0:
        raise ValueError('missing ' + key)
    i = text.index(':', k) + 1
    while text[i] in ' \t':
        i += 1
    if text[i] == '"':
        end = text.index('"', i + 1)
        return text[i + 1:end]
    end = i
    while end < len(text) and text[end] not in ',}] \r\n':
        end += 1
    return float(text[i:end])


# ---------------------------------------------------------------- drive helpers
def start_steering(steering, speed):
    """Emulates SPIKE MotorPair.start(steering, speed): steering -100..100,
    speed in percent. The inner wheel slows, stops at |50| and reverses at |100|."""
    steering = max(-100, min(100, steering))
    dps = speed * DPS_PER_PERCENT
    inner = dps * (100 - 2 * abs(steering)) / 100
    if steering >= 0:
        left_motor.run(dps)
        right_motor.run(inner)
    else:
        left_motor.run(inner)
        right_motor.run(dps)


def stop_drive():
    left_motor.stop()
    right_motor.stop()


# ---------------------------------------------------------------- position reporting
def recordXYZ():
    global drive_speed
    msgStr = '{{"x": {0:.1f}, "z": {1:.1f}}}'.format(new_x, new_y)
    result = ask(msgStr)
    if len(result) > 0:
        try:
            command = json_field(result, 'Command')
            if command == 'STOP':
                drive_speed = 0
                prhub.display.icon(Icon.FALSE)
            if command == 'GO':
                drive_speed = max_speed
                prhub.display.icon(Icon.TRIANGLE_RIGHT)
            color = json_field(result, 'Color')
            if color == 'RED':
                prhub.light.on(Color.RED)
            elif color == 'BLUE':
                prhub.light.on(Color.BLUE)
            else:
                prhub.light.off()
            updateXY(json_field(result, 'x'), json_field(result, 'z'))
        except Exception as e:
            print('ERROR : ' + str(e))


# update the estimated position of the robot using its wheel encoder readings
def update_odometry():
    global prev_ticks_left, prev_ticks_right, angle, degrees, d_center
    R = 2.8
    N = 360.0

    ticks_left = left_motor.angle()
    ticks_right = right_motor.angle()

    d_ticks_left = ticks_left - prev_ticks_left
    d_ticks_right = ticks_right - prev_ticks_right

    # left motor direction is already handled by Direction.COUNTERCLOCKWISE
    d_left_wheel = 2 * pi * R * (d_ticks_left / N)
    d_right_wheel = 2 * pi * R * (d_ticks_right / N)
    d_center = 0.5 * (d_left_wheel + d_right_wheel)

    # heading() is clockwise-positive like the SPIKE yaw, but not wrapped to +/-180
    degrees = (prhub.imu.heading() + initial_degrees) % 360
    angle = radians(degrees)
    updateXY(new_x + ((d_center * cos(angle)) / 10),
             new_y + ((d_center * sin(angle)) / 10))

    prev_ticks_left = ticks_left
    prev_ticks_right = ticks_right


def line_follow_to_object():
    global drive_speed
    object_reached = False
    left_motor.reset_angle(0)
    right_motor.reset_angle(0)
    prhub.imu.reset_heading(0)
    clock = StopWatch()
    lastRecordT = -1000
    drive_speed = 0
    print('Start')
    stopcount = 0
    isstopped = False
    while not object_reached:
        update_odometry()
        currentT = clock.time()
        if currentT - lastRecordT >= 1000:
            recordXYZ()
            lastRecordT = currentT
        # Pybricks returns mm (2000 when nothing is seen); the original used cm
        distance = distance_sensor.distance() / 10
        if distance > 4:
            isstopped = False
            start_steering((color_sensor.reflection() - 50) * 3, drive_speed)
        else:
            if stopcount > 500:
                print(str(stopcount))
                object_reached = True
            else:
                if not isstopped:
                    # NOTE: the original had `isstopped==True` (a comparison, not an
                    # assignment), so stopcount grows every loop while blocked.
                    # Kept as-is to preserve behavior.
                    stopcount += 1
                start_steering(0, 0)
    stop_drive()


def updateXY(x, y):
    global new_x, new_y
    new_x = x
    new_y = y
    print(new_x)
    print(new_y)


# ---------------------------------------------------------------- execute
bp = startbackpack()
prhub.display.text('AMR1')
prhub.speaker.beep()
line_follow_to_object()
