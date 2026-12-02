// Basic demo for accelerometer readings from Adafruit MPU6050

// ESP32 Guide: https://RandomNerdTutorials.com/esp32-mpu-6050-accelerometer-gyroscope-arduino/
// ESP8266 Guide: https://RandomNerdTutorials.com/esp8266-nodemcu-mpu-6050-accelerometer-gyroscope-arduino/
// Arduino Guide: https://RandomNerdTutorials.com/arduino-mpu-6050-accelerometer-gyroscope/

#include <Adafruit_MPU6050.h>
#include <Adafruit_Sensor.h>
#include <Wire.h>
#include <math.h>

float deadzone(float data);


// data

sensors_event_t a, g, temp;

float rotX, rotY, rotZ;

float Ax, Ay, Az;
float Gx, Gy, Gz;

float roll, pitch, yaw;

float epsilon = 0.1;
int aimBtn = 6;
int shootBtn = 7;

//calibration
float xMax = 1.02;
float xMin = -0.96;
float yMin = -1.03;
float yMax = 0.98;
float zMax = 1;
float zMin = -1.05;


float xOffset = (xMax + xMin)/2;
float yOffset = (yMax + yMin)/2;
float zOffset = (zMax + zMin)/2;

float xScale = 2 / (xMax - xMin);
float yScale = 2 / (yMax - yMin);
float zScale = 2 / (zMax - zMin);

float yawOffset = -0.02;


Adafruit_MPU6050 mpu;

const unsigned long sampleIntervalUs = 10000; // 100 Hz sampling & serial output
unsigned long lastMicros;
bool accelInitialized = false;

void setup(void) {
  Serial.begin(115200);
  while (!Serial)
    delay(10); // will pause Zero, Leonardo, etc until serial console opens

  Serial.println("Adafruit MPU6050 test!");

  // Try to initialize!
  if (!mpu.begin()) {
    Serial.println("Failed to find MPU6050 chip");
    while (1) {
      delay(10);
    }
  }
  Serial.println("MPU6050 Found!");

  mpu.setAccelerometerRange(MPU6050_RANGE_2_G);
  Serial.print("Accelerometer range set to: ");
  switch (mpu.getAccelerometerRange()) {
  case MPU6050_RANGE_2_G:
    Serial.println("+-2G");
    break;
  case MPU6050_RANGE_4_G:
    Serial.println("+-4G");
    break;
  case MPU6050_RANGE_8_G:
    Serial.println("+-8G");
    break;
  case MPU6050_RANGE_16_G:
    Serial.println("+-16G");
    break;
  }
  mpu.setGyroRange(MPU6050_RANGE_500_DEG);
  Serial.print("Gyro range set to: ");
  switch (mpu.getGyroRange()) {
  case MPU6050_RANGE_250_DEG:
    Serial.println("+- 250 deg/s");
    break;
  case MPU6050_RANGE_500_DEG:
    Serial.println("+- 500 deg/s");
    break;
  case MPU6050_RANGE_1000_DEG:
    Serial.println("+- 1000 deg/s");
    break;
  case MPU6050_RANGE_2000_DEG:
    Serial.println("+- 2000 deg/s");
    break;
  }

  mpu.setFilterBandwidth(MPU6050_BAND_21_HZ);
  Serial.print("Filter bandwidth set to: ");
  switch (mpu.getFilterBandwidth()) {
  case MPU6050_BAND_260_HZ:
    Serial.println("260 Hz");
    break;
  case MPU6050_BAND_184_HZ:
    Serial.println("184 Hz");
    break;
  case MPU6050_BAND_94_HZ:
    Serial.println("94 Hz");
    break;
  case MPU6050_BAND_44_HZ:
    Serial.println("44 Hz");
    break;
  case MPU6050_BAND_21_HZ:
    Serial.println("21 Hz");
    break;
  case MPU6050_BAND_10_HZ:
    Serial.println("10 Hz");
    break;
  case MPU6050_BAND_5_HZ:
    Serial.println("5 Hz");
    break;
  }

  // float yawSum = 0;
  // for(int i = 0; i < 100; i++){
  //   mpu.getEvent(&a, &g, &temp);
  //   yawSum += g.gyro.z;
  //   delay(50);
  // }

  // yawOffset = yawSum / 100;
  // Serial.print("yawOffset:");
  // Serial.println(yawOffset);


  Serial.println("");

  pinMode(aimBtn, INPUT_PULLDOWN);
  pinMode(shootBtn, INPUT_PULLDOWN);

  accelInitialized = false;
  lastMicros = micros();
}

void loop() {
  unsigned long nowMicros = micros();
  unsigned long elapsedUs = nowMicros - lastMicros;
  if (elapsedUs < sampleIntervalUs) return;
  lastMicros = nowMicros;

  float dtSec = elapsedUs * 1e-6f;
  if (dtSec > 0.1f) dtSec = 0.01f;

  /* Get new sensor events with the readings */
  mpu.getEvent(&a, &g, &temp);

  float rawAx = ((a.acceleration.x / 9.81f) - xOffset) * xScale;
  float rawAy = ((a.acceleration.y / 9.81f) - yOffset) * yScale;
  float rawAz = ((a.acceleration.z / 9.81f) - zOffset) * zScale;

  if (!accelInitialized) {
    Ax = rawAx;
    Ay = rawAy;
    Az = rawAz;
    accelInitialized = true;
  } else {
    const float accelTau = 0.04f;
    float alpha = dtSec / (accelTau + dtSec);
    Ax += (rawAx - Ax) * alpha;
    Ay += (rawAy - Ay) * alpha;
    Az += (rawAz - Az) * alpha;
  }

  pitch = atan2f(Ay, sqrtf(Az * Az + Ax * Ax));
  roll = atan2f(Ax, sqrtf(Az * Az + Ay * Ay));

  float gyroZ = g.gyro.z - yawOffset;
  if (fabsf(gyroZ) > 0.015f) {
    yaw -= gyroZ * dtSec;
  }

  Serial.print(roll, 4);
  Serial.print(",");
  Serial.print(pitch, 4);
  Serial.print(",");
  Serial.print(yaw, 4);
  Serial.print(",");
  Serial.print(digitalRead(aimBtn));
  Serial.print(",");
  Serial.println(digitalRead(shootBtn));
}

