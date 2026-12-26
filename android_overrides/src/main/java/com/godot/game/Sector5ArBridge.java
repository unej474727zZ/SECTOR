package com.godot.game;

import android.Manifest;
import android.annotation.SuppressLint;
import android.app.Activity;
import android.content.Context;
import android.content.pm.PackageManager;
import android.graphics.ImageFormat;
import android.graphics.Rect;
import android.graphics.YuvImage;
import android.hardware.Sensor;
import android.hardware.SensorEvent;
import android.hardware.SensorEventListener;
import android.hardware.SensorManager;
import android.hardware.camera2.CameraAccessException;
import android.hardware.camera2.CameraCaptureSession;
import android.hardware.camera2.CameraCharacteristics;
import android.hardware.camera2.CameraDevice;
import android.hardware.camera2.CameraManager;
import android.hardware.camera2.CaptureRequest;
import android.hardware.camera2.params.StreamConfigurationMap;
import android.location.Location;
import android.location.LocationListener;
import android.location.LocationManager;
import android.media.Image;
import android.media.ImageReader;
import android.os.Bundle;
import android.os.Handler;
import android.os.HandlerThread;
import android.util.Log;
import android.util.Size;
import android.view.Surface;

import androidx.annotation.NonNull;
import androidx.core.app.ActivityCompat;
import androidx.core.content.ContextCompat;

import org.godotengine.godot.Godot;
import org.godotengine.godot.plugin.GodotPlugin;
import org.godotengine.godot.plugin.UsedByGodot;

import java.io.ByteArrayOutputStream;
import java.nio.ByteBuffer;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.concurrent.atomic.AtomicInteger;

/**
 * Puente nativo Android para Realidad Aumentada / Mixta (Sector 5 · Maracay Destructible).
 * Usa 100% APIs nativas del SDK Android (Camera2 + SensorManager 9-DoF + LocationManager GPS)
 * sin dependencias externas de ARCore ni librerias pesadas.
 */
public class Sector5ArBridge extends GodotPlugin implements SensorEventListener, LocationListener {
	private static final String TAG = "Sector5AR";
	private static final int REQ_CODE_AR_PERMS = 5109;

	private final Object frameLock = new Object();
	private final Object sensorLock = new Object();
	private final Object gpsLock = new Object();

	private volatile boolean arActive = false;
	private volatile String statusText = "AR_LISTO";

	// Camera2 (ping-pong lock-free RGB buffers + bulk ByteBuffer copies + async JPEG)
	private HandlerThread bgThread;
	private Handler bgHandler;
	private CameraDevice cameraDevice;
	private CameraCaptureSession captureSession;
	private ImageReader imageReader;
	private ImageReader hdJpegReader;
	private int hdWidth = 1280;
	private int hdHeight = 720;
	private int sensorOrientation = 90;
	private int outWidth = 480;
	private int outHeight = 270;
	private byte[] readyRgb = null;
	private byte[] workRgb = null;
	private byte[] yPlaneArr = null;
	private byte[] uPlaneArr = null;
	private byte[] vPlaneArr = null;
	private byte[] latestNv21 = null;
	private int nv21Width = 0;
	private int nv21Height = 0;
	private long lastNv21Ns = 0L;
	private volatile boolean nv21Requested = false;
	private volatile boolean jpegPending = false;
	private byte[] readyJpeg = null;
	private final Object jpegLock = new Object();
	private final AtomicInteger frameCounter = new AtomicInteger(0);
	private long lastFrameNs = 0L;
	private volatile int cachedDisplayRot = Surface.ROTATION_90;
	private long lastDisplayRotCheckNs = 0L;

	// Sensores 9-DoF (Norte Geografico) + 6-DoF (Game Rotation sin deriva)
	private SensorManager sensorManager;
	private final float[] rotMatrix = new float[9];
	private final float[] remapMatrix = new float[9];
	private final float[] orientVals = new float[3];
	private float azimuthNorthDeg = 0.0f;
	private float pitchNorthDeg = 0.0f;
	private float rollNorthDeg = 0.0f;
	private float gameYawDeg = 0.0f;
	private float gamePitchDeg = 0.0f;
	private float gameRollDeg = 0.0f;
	private boolean hasRotSensor = false;
	private boolean hasGameSensor = false;

	// GPS real
	private LocationManager locationManager;
	private double gpsLat = 0.0;
	private double gpsLon = 0.0;
	private double gpsAcc = 999.0;
	private double gpsAlt = 0.0;
	private double gpsSpeed = 0.0;
	private boolean hasGpsFix = false;

	public Sector5ArBridge(Godot godot) {
		super(godot);
	}

	@NonNull
	@Override
	public String getPluginName() {
		return "Sector5ArBridge";
	}

	@UsedByGodot
	public boolean hasCameraPermission() {
		Activity act = getActivity();
		if (act == null) return false;
		return ContextCompat.checkSelfPermission(act, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED;
	}

	@UsedByGodot
	public boolean hasLocationPermission() {
		Activity act = getActivity();
		if (act == null) return false;
		return ContextCompat.checkSelfPermission(act, Manifest.permission.ACCESS_FINE_LOCATION) == PackageManager.PERMISSION_GRANTED
				|| ContextCompat.checkSelfPermission(act, Manifest.permission.ACCESS_COARSE_LOCATION) == PackageManager.PERMISSION_GRANTED;
	}

	@UsedByGodot
	public void requestPermissions() {
		Activity act = getActivity();
		if (act == null) return;
		act.runOnUiThread(() -> ActivityCompat.requestPermissions(
				act,
				new String[]{
						Manifest.permission.CAMERA,
						Manifest.permission.ACCESS_FINE_LOCATION,
						Manifest.permission.ACCESS_COARSE_LOCATION
				},
				REQ_CODE_AR_PERMS
		));
	}

	@Override
	public void onMainRequestPermissionsResult(int requestCode, String[] permissions, int[] grantResults) {
		if (requestCode == REQ_CODE_AR_PERMS) {
			if (hasCameraPermission()) {
				statusText = "PERMISOS_OK";
			} else {
				statusText = "PERMISO_CAMARA_DENEGADO";
			}
		}
	}

	@UsedByGodot
	public boolean startAr(int reqWidth, int reqHeight) {
		Activity act = getActivity();
		if (act == null) {
			statusText = "SIN_ACTIVIDAD";
			return false;
		}
		if (!hasCameraPermission()) {
			statusText = "FALTA_PERMISO_CAMARA";
			requestPermissions();
			return false;
		}
		if (arActive) return true;

		arActive = true;
		frameCounter.set(0);
		lastFrameNs = 0L;
		lastNv21Ns = 0L;
		jpegPending = false;
		synchronized (jpegLock) { readyJpeg = null; }
		outWidth = Math.max(240, Math.min(reqWidth, 640));
		outHeight = Math.max(135, Math.min(reqHeight, 360));
		statusText = "INICIANDO_AR";

		startBackgroundThread();
		refreshDisplayRotation(act, true);
		startSensors(act);
		startLocation(act);
		openBackCamera(act);
		return true;
	}

	private void refreshDisplayRotation(Activity act, boolean force) {
		long nowNs = System.nanoTime();
		if (!force && (nowNs - lastDisplayRotCheckNs) < 600_000_000L) return;
		lastDisplayRotCheckNs = nowNs;
		try {
			if (act != null && act.getWindowManager() != null && act.getWindowManager().getDefaultDisplay() != null) {
				cachedDisplayRot = act.getWindowManager().getDefaultDisplay().getRotation();
			}
		} catch (Throwable ignored) {}
	}

	@UsedByGodot
	public void stopAr() {
		arActive = false;
		jpegPending = false;
		closeCamera();
		stopSensors();
		stopLocation();
		stopBackgroundThread();
		statusText = "AR_DETENIDO";
	}

	@Override
	public void onMainPause() {
		if (arActive) {
			closeCamera();
			stopSensors();
			stopLocation();
		}
	}

	@Override
	public void onMainResume() {
		if (arActive) {
			Activity act = getActivity();
			if (act != null && hasCameraPermission()) {
				startBackgroundThread();
				refreshDisplayRotation(act, true);
				startSensors(act);
				startLocation(act);
				openBackCamera(act);
			}
		}
	}

	@Override
	public void onMainDestroy() {
		stopAr();
	}

	@UsedByGodot
	public int getFrameCounter() {
		return frameCounter.get();
	}

	@UsedByGodot
	public int getFrameWidth() {
		synchronized (frameLock) {
			return outWidth;
		}
	}

	@UsedByGodot
	public int getFrameHeight() {
		synchronized (frameLock) {
			return outHeight;
		}
	}

	@UsedByGodot
	public byte[] getLatestRgbFrame() {
		synchronized (frameLock) {
			if (readyRgb == null) return new byte[0];
			byte[] copy = new byte[readyRgb.length];
			System.arraycopy(readyRgb, 0, copy, 0, readyRgb.length);
			return copy;
		}
	}

	@UsedByGodot
	public void requestJpegSnapshotAsync(int quality) {
		if (!arActive || jpegPending || bgHandler == null) return;
		jpegPending = true;
		nv21Requested = true;
		final int q = Math.max(40, Math.min(92, quality));
		bgHandler.post(() -> {
			try {
				byte[] jpg = captureJpegSnapshot(q);
				synchronized (jpegLock) {
					readyJpeg = (jpg != null && jpg.length >= 256) ? jpg : null;
				}
			} catch (Throwable t) {
				Log.e(TAG, "Error async JPEG snapshot: " + t.getMessage());
			} finally {
				jpegPending = false;
			}
		});
	}

	@UsedByGodot
	public void requestHdJpegSnapshotAsync(int quality) {
		if (!arActive || jpegPending || bgHandler == null) return;
		if (cameraDevice == null || captureSession == null || hdJpegReader == null) {
			requestJpegSnapshotAsync(quality);
			return;
		}
		jpegPending = true;
		final byte q = (byte) Math.max(55, Math.min(95, quality));
		bgHandler.post(() -> {
			try {
				if (cameraDevice == null || captureSession == null || hdJpegReader == null) {
					jpegPending = false;
					requestJpegSnapshotAsync(quality);
					return;
				}
				CaptureRequest.Builder cap = cameraDevice.createCaptureRequest(CameraDevice.TEMPLATE_STILL_CAPTURE);
				cap.addTarget(hdJpegReader.getSurface());
				cap.set(CaptureRequest.CONTROL_AF_MODE, CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_VIDEO);
				cap.set(CaptureRequest.CONTROL_AE_MODE, CaptureRequest.CONTROL_AE_MODE_ON);
				cap.set(CaptureRequest.JPEG_QUALITY, q);
				int jpegOri = (cachedDisplayRot == Surface.ROTATION_270) ? 180 : 0;
				cap.set(CaptureRequest.JPEG_ORIENTATION, jpegOri);
				captureSession.capture(cap.build(), null, bgHandler);
			} catch (Throwable t) {
				Log.e(TAG, "Fallback NV21 tras error HD JPEG: " + t.getMessage());
				jpegPending = false;
				requestJpegSnapshotAsync(quality);
			}
		});
	}

	@UsedByGodot
	public byte[] pollJpegSnapshot() {
		synchronized (jpegLock) {
			if (readyJpeg == null) return new byte[0];
			byte[] out = readyJpeg;
			readyJpeg = null;
			return out;
		}
	}

	@UsedByGodot
	public byte[] captureJpegSnapshot(int quality) {
		byte[] nv21Copy;
		int w, h;
		synchronized (frameLock) {
			if (latestNv21 == null || nv21Width <= 0 || nv21Height <= 0) return new byte[0];
			nv21Copy = new byte[latestNv21.length];
			System.arraycopy(latestNv21, 0, nv21Copy, 0, latestNv21.length);
			w = nv21Width;
			h = nv21Height;
		}
		try {
			int q = Math.max(40, Math.min(92, quality));
			YuvImage yuv = new YuvImage(nv21Copy, ImageFormat.NV21, w, h, null);
			ByteArrayOutputStream baos = new ByteArrayOutputStream(48 * 1024);
			yuv.compressToJpeg(new Rect(0, 0, w, h), q, baos);
			return baos.toByteArray();
		} catch (Throwable t) {
			Log.e(TAG, "Error JPEG snapshot: " + t.getMessage());
			return new byte[0];
		}
	}

	@UsedByGodot
	public float[] getOrientationData() {
		synchronized (sensorLock) {
			return new float[]{
					azimuthNorthDeg,
					pitchNorthDeg,
					rollNorthDeg,
					gameYawDeg,
					gamePitchDeg,
					gameRollDeg,
					hasRotSensor ? 1.0f : 0.0f,
					hasGameSensor ? 1.0f : 0.0f
			};
		}
	}

	@UsedByGodot
	public double[] getGpsData() {
		synchronized (gpsLock) {
			return new double[]{
					gpsLat,
					gpsLon,
					gpsAcc,
					gpsAlt,
					gpsSpeed,
					hasGpsFix ? 1.0 : 0.0
			};
		}
	}

	@UsedByGodot
	public String getStatusText() {
		return statusText;
	}

	// =========================================================================
	// SENSORES 9-DoF / 6-DoF
	// =========================================================================
	private void startSensors(Activity act) {
		try {
			sensorManager = (SensorManager) act.getSystemService(Context.SENSOR_SERVICE);
			if (sensorManager == null) return;
			Sensor rotVec = sensorManager.getDefaultSensor(Sensor.TYPE_ROTATION_VECTOR);
			if (rotVec != null) {
				if (bgHandler != null) sensorManager.registerListener(this, rotVec, SensorManager.SENSOR_DELAY_GAME, bgHandler);
				else sensorManager.registerListener(this, rotVec, SensorManager.SENSOR_DELAY_GAME);
			}
			Sensor gameVec = sensorManager.getDefaultSensor(Sensor.TYPE_GAME_ROTATION_VECTOR);
			if (gameVec != null) {
				if (bgHandler != null) sensorManager.registerListener(this, gameVec, SensorManager.SENSOR_DELAY_GAME, bgHandler);
				else sensorManager.registerListener(this, gameVec, SensorManager.SENSOR_DELAY_GAME);
			}
		} catch (Throwable t) {
			Log.e(TAG, "Error sensores: " + t.getMessage());
		}
	}

	private void stopSensors() {
		try {
			if (sensorManager != null) sensorManager.unregisterListener(this);
		} catch (Throwable ignored) {}
	}

	@Override
	public void onSensorChanged(SensorEvent event) {
		if (event == null || event.values == null) return;
		int type = event.sensor.getType();
		if (type != Sensor.TYPE_ROTATION_VECTOR && type != Sensor.TYPE_GAME_ROTATION_VECTOR) return;

		try {
			SensorManager.getRotationMatrixFromVector(rotMatrix, event.values);
			// rotMatrix mapea Device -> World ENU (East=+X, North=+Y, Up=+Z).
			// La camara trasera siempre apunta exactamente por -Z_device = (-R[2], -R[5], -R[8]),
			// independientemente de la rotacion de pantalla (landscape 90°, 270° o portrait) y sin fallos de remapCoordinateSystem!
			float camEast  = -rotMatrix[2];
			float camNorth = -rotMatrix[5];
			float camUp    = -rotMatrix[8];

			float clampedUp = Math.max(-1.0f, Math.min(1.0f, camUp));
			float pitch = (float) Math.toDegrees(Math.asin(clampedUp)); // 0° horizonte, +90° techo/cielo, -90° suelo

			float horizLen = (float) Math.hypot(camEast, camNorth);
			float az;
			if (horizLen >= 0.16f) {
				az = (float) Math.toDegrees(Math.atan2(camEast, camNorth));
				if (az < 0.0f) az += 360.0f;
			} else {
				synchronized (sensorLock) {
					az = (type == Sensor.TYPE_ROTATION_VECTOR) ? azimuthNorthDeg : gameYawDeg;
				}
			}

			int displayRot = cachedDisplayRot;
			float rightUp = (displayRot == Surface.ROTATION_270) ? rotMatrix[7] : -rotMatrix[7];
			float topUp   = (displayRot == Surface.ROTATION_270) ? -rotMatrix[6] : rotMatrix[6];
			float roll = (float) Math.toDegrees(Math.atan2(rightUp, Math.max(0.05f, Math.abs(topUp))));

			synchronized (sensorLock) {
				if (type == Sensor.TYPE_ROTATION_VECTOR) {
					azimuthNorthDeg = az;
					pitchNorthDeg = pitch;
					rollNorthDeg = roll;
					hasRotSensor = true;
				} else {
					gameYawDeg = az;
					gamePitchDeg = pitch;
					gameRollDeg = roll;
					hasGameSensor = true;
				}
			}
		} catch (Throwable ignored) {}
	}

	@Override
	public void onAccuracyChanged(Sensor sensor, int accuracy) {}

	// =========================================================================
	// GPS NATIVO (LocationManager)
	// =========================================================================
	@SuppressLint("MissingPermission")
	private void startLocation(Activity act) {
		if (!hasLocationPermission()) return;
		act.runOnUiThread(() -> {
			try {
				locationManager = (LocationManager) act.getSystemService(Context.LOCATION_SERVICE);
				if (locationManager == null) return;
				Location lastGps = null;
				Location lastNet = null;
				if (locationManager.isProviderEnabled(LocationManager.GPS_PROVIDER)) {
					lastGps = locationManager.getLastKnownLocation(LocationManager.GPS_PROVIDER);
					locationManager.requestLocationUpdates(LocationManager.GPS_PROVIDER, 1000L, 1.0f, this);
				}
				if (locationManager.isProviderEnabled(LocationManager.NETWORK_PROVIDER)) {
					lastNet = locationManager.getLastKnownLocation(LocationManager.NETWORK_PROVIDER);
					locationManager.requestLocationUpdates(LocationManager.NETWORK_PROVIDER, 2000L, 2.0f, this);
				}
				Location best = (lastGps != null) ? lastGps : lastNet;
				if (best != null) onLocationChanged(best);
			} catch (Throwable t) {
				Log.e(TAG, "Error GPS: " + t.getMessage());
			}
		});
	}

	private void stopLocation() {
		Activity act = getActivity();
		if (act == null || locationManager == null) return;
		act.runOnUiThread(() -> {
			try {
				if (locationManager != null) locationManager.removeUpdates(this);
			} catch (Throwable ignored) {}
		});
	}

	@Override
	public void onLocationChanged(@NonNull Location loc) {
		synchronized (gpsLock) {
			gpsLat = loc.getLatitude();
			gpsLon = loc.getLongitude();
			gpsAcc = loc.hasAccuracy() ? loc.getAccuracy() : 15.0;
			gpsAlt = loc.hasAltitude() ? loc.getAltitude() : 0.0;
			gpsSpeed = loc.hasSpeed() ? loc.getSpeed() : 0.0;
			hasGpsFix = true;
		}
	}

	@Override public void onStatusChanged(String provider, int status, Bundle extras) {}
	@Override public void onProviderEnabled(@NonNull String provider) {}
	@Override public void onProviderDisabled(@NonNull String provider) {}

	// =========================================================================
	// CAMERA2 TRASERA (YUV_420_888 -> RGB888 rapido + buffer NV21 para JPEG)
	// =========================================================================
	private void startBackgroundThread() {
		if (bgThread != null) return;
		bgThread = new HandlerThread("Sector5ArCameraBg");
		bgThread.start();
		bgHandler = new Handler(bgThread.getLooper());
	}

	private void stopBackgroundThread() {
		if (bgThread == null) return;
		try {
			bgThread.quitSafely();
			bgThread.join(400);
		} catch (Throwable ignored) {}
		bgThread = null;
		bgHandler = null;
	}

	@SuppressLint("MissingPermission")
	private void openBackCamera(Activity act) {
		try {
			CameraManager mgr = (CameraManager) act.getSystemService(Context.CAMERA_SERVICE);
			if (mgr == null) {
				statusText = "SIN_CAMERA_MGR";
				return;
			}
			String backId = null;
			for (String id : mgr.getCameraIdList()) {
				CameraCharacteristics cc = mgr.getCameraCharacteristics(id);
				Integer facing = cc.get(CameraCharacteristics.LENS_FACING);
				if (facing != null && facing == CameraCharacteristics.LENS_FACING_BACK) {
					backId = id;
					Integer ori = cc.get(CameraCharacteristics.SENSOR_ORIENTATION);
					sensorOrientation = ori != null ? ori : 90;
					StreamConfigurationMap map = cc.get(CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP);
					if (map != null) {
						Size[] sizes = map.getOutputSizes(ImageFormat.YUV_420_888);
						Size chosen = chooseOptimalSize(sizes, outWidth, outHeight);
						if (chosen != null) {
							synchronized (frameLock) {
								outWidth = chosen.getWidth();
								outHeight = chosen.getHeight();
							}
						}
						Size[] jpegSizes = map.getOutputSizes(ImageFormat.JPEG);
						Size chosenHd = chooseHdJpegSize(jpegSizes, 1280, 720);
						if (chosenHd != null) {
							hdWidth = chosenHd.getWidth();
							hdHeight = chosenHd.getHeight();
						}
					}
					break;
				}
			}
			if (backId == null) {
				statusText = "SIN_CAMARA_TRASERA";
				return;
			}

			final int capW = outWidth;
			final int capH = outHeight;
			imageReader = ImageReader.newInstance(capW, capH, ImageFormat.YUV_420_888, 3);
			imageReader.setOnImageAvailableListener(this::onCameraImageAvailable, bgHandler);
			try {
				hdJpegReader = ImageReader.newInstance(hdWidth, hdHeight, ImageFormat.JPEG, 2);
				hdJpegReader.setOnImageAvailableListener(this::onHdJpegAvailable, bgHandler);
			} catch (Throwable t) {
				hdJpegReader = null;
				Log.w(TAG, "HD JPEG reader deshabilitado, usando NV21: " + t.getMessage());
			}

			mgr.openCamera(backId, new CameraDevice.StateCallback() {
				@Override
				public void onOpened(@NonNull CameraDevice camera) {
					cameraDevice = camera;
					createPreviewSession();
				}

				@Override
				public void onDisconnected(@NonNull CameraDevice camera) {
					camera.close();
					cameraDevice = null;
					statusText = "CAMARA_DESCONECTADA";
				}

				@Override
				public void onError(@NonNull CameraDevice camera, int error) {
					camera.close();
					cameraDevice = null;
					statusText = "CAMARA_ERR_" + error;
				}
			}, bgHandler);
		} catch (CameraAccessException | SecurityException e) {
			statusText = "CAMARA_EX_" + e.getClass().getSimpleName();
			Log.e(TAG, "Error openBackCamera: " + e.getMessage());
		}
	}

	private Size chooseOptimalSize(Size[] sizes, int targetW, int targetH) {
		if (sizes == null || sizes.length == 0) return null;
		float targetAspect = (targetH > 0) ? ((float) targetW / (float) targetH) : (16.0f / 9.0f);
		Size best = null;
		float bestScore = Float.MAX_VALUE;
		for (Size s : sizes) {
			int w = s.getWidth();
			int h = s.getHeight();
			if (w < 320 || w > 960 || h < 180 || h > 640) continue;
			float aspect = (h > 0) ? ((float) w / (float) h) : 1.333f;
			// Priorizar formatos widescreen nitidos (ej. 640x360, 480x270, 640x480) y penalizar 320x240 borroso/estirado
			float score = Math.abs(w - targetW) + Math.abs(h - targetH) * 1.6f
					+ Math.abs(aspect - targetAspect) * 580.0f
					+ (w < 480 ? 750.0f : 0.0f);
			if (score < bestScore) {
				bestScore = score;
				best = s;
			}
		}
		return best != null ? best : sizes[0];
	}

	private Size chooseHdJpegSize(Size[] sizes, int targetW, int targetH) {
		if (sizes == null || sizes.length == 0) return null;
		float targetAspect = 16.0f / 9.0f;
		Size best = null;
		float bestScore = Float.MAX_VALUE;
		for (Size s : sizes) {
			int w = s.getWidth();
			int h = s.getHeight();
			if (w < 960 || w > 1920 || h < 540 || h > 1080) continue;
			float aspect = (h > 0) ? ((float) w / (float) h) : 1.333f;
			float score = Math.abs(w - targetW) + Math.abs(h - targetH) * 1.4f + Math.abs(aspect - targetAspect) * 650.0f;
			if (score < bestScore) {
				bestScore = score;
				best = s;
			}
		}
		return best;
	}

	private void onHdJpegAvailable(ImageReader reader) {
		Image img = null;
		try {
			img = reader.acquireLatestImage();
			if (img == null) return;
			Image.Plane[] planes = img.getPlanes();
			if (planes != null && planes.length > 0) {
				ByteBuffer buf = planes[0].getBuffer();
				byte[] bytes = new byte[buf.remaining()];
				buf.get(bytes);
				synchronized (jpegLock) {
					readyJpeg = (bytes.length >= 256) ? bytes : null;
				}
			}
		} catch (Throwable t) {
			Log.e(TAG, "Error leyendo HD JPEG: " + t.getMessage());
		} finally {
			if (img != null) img.close();
			jpegPending = false;
		}
	}

	private void createPreviewSession() {
		if (cameraDevice == null || imageReader == null) return;
		try {
			Surface surface = imageReader.getSurface();
			CaptureRequest.Builder builder = cameraDevice.createCaptureRequest(CameraDevice.TEMPLATE_PREVIEW);
			builder.addTarget(surface);
			builder.set(CaptureRequest.CONTROL_AF_MODE, CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_VIDEO);
			builder.set(CaptureRequest.CONTROL_AE_MODE, CaptureRequest.CONTROL_AE_MODE_ON);

			List<Surface> targets = (hdJpegReader != null)
					? Arrays.asList(surface, hdJpegReader.getSurface())
					: Collections.singletonList(surface);

			cameraDevice.createCaptureSession(targets, new CameraCaptureSession.StateCallback() {
				@Override
				public void onConfigured(@NonNull CameraCaptureSession session) {
					if (cameraDevice == null) return;
					captureSession = session;
					try {
						session.setRepeatingRequest(builder.build(), null, bgHandler);
						statusText = "CAM2_ACTIVA_" + outWidth + "x" + outHeight + (hdJpegReader != null ? ("_HD" + hdWidth) : "");
					} catch (CameraAccessException e) {
						statusText = "SESSION_ERR";
					}
				}

				@Override
				public void onConfigureFailed(@NonNull CameraCaptureSession session) {
					if (hdJpegReader != null) {
						// Fallback seguro a 1 sola superficie si el dispositivo rechaza 2 superficies simultáneas
						try { hdJpegReader.close(); } catch (Throwable ignored) {}
						hdJpegReader = null;
						createPreviewSession();
					} else {
						statusText = "CONFIG_CAM_FALLO";
					}
				}
			}, bgHandler);
		} catch (CameraAccessException e) {
			statusText = "PREVIEW_EX";
		}
	}

	private void closeCamera() {
		try {
			if (captureSession != null) { captureSession.close(); captureSession = null; }
			if (cameraDevice != null) { cameraDevice.close(); cameraDevice = null; }
			if (imageReader != null) { imageReader.close(); imageReader = null; }
			if (hdJpegReader != null) { hdJpegReader.close(); hdJpegReader = null; }
		} catch (Throwable ignored) {}
	}

	private void onCameraImageAvailable(ImageReader reader) {
		Image img = null;
		try {
			img = reader.acquireLatestImage();
			if (img == null || !arActive) return;

			// Limitar conversion CPU a ~22 FPS (45 ms) con copia masiva + ping-pong sin bloqueo para video nitido y fluido en Godot
			long nowNs = System.nanoTime();
			if (nowNs - lastFrameNs < 45_000_000L && frameCounter.get() > 0) {
				return;
			}
			lastFrameNs = nowNs;

			int w = img.getWidth();
			int h = img.getHeight();
			Image.Plane[] planes = img.getPlanes();
			if (planes == null || planes.length < 3) return;

			ByteBuffer yBuf = planes[0].getBuffer();
			ByteBuffer uBuf = planes[1].getBuffer();
			ByteBuffer vBuf = planes[2].getBuffer();

			int yLim = yBuf.remaining();
			int uLim = uBuf.remaining();
			int vLim = vBuf.remaining();
			if (yLim <= 0 || uLim <= 0 || vLim <= 0) return;

			// Copia bulk de los planos a arrays Java locales (10-20x mas rapido que 230k llamadas ByteBuffer.get(idx))
			if (yPlaneArr == null || yPlaneArr.length < yLim) yPlaneArr = new byte[yLim];
			if (uPlaneArr == null || uPlaneArr.length < uLim) uPlaneArr = new byte[uLim];
			if (vPlaneArr == null || vPlaneArr.length < vLim) vPlaneArr = new byte[vLim];
			yBuf.get(yPlaneArr, 0, yLim);
			uBuf.get(uPlaneArr, 0, uLim);
			vBuf.get(vPlaneArr, 0, vLim);

			int yRowStride = planes[0].getRowStride();
			int yPixStride = planes[0].getPixelStride();
			int uRowStride = planes[1].getRowStride();
			int uPixStride = planes[1].getPixelStride();
			int vRowStride = planes[2].getRowStride();
			int vPixStride = planes[2].getPixelStride();

			// Refrescar rotacion de pantalla cacheada como maximo cada 600ms (0 IPC Binder por frame)
			refreshDisplayRotation(getActivity(), false);
			boolean flip180 = (cachedDisplayRot == Surface.ROTATION_270);

			int rgbLen = w * h * 3;
			if (workRgb == null || workRgb.length != rgbLen) {
				workRgb = new byte[rgbLen];
			}

			// Solo actualizar buffer NV21 cada 1.5s o cuando se pida captura VPS (ahorra 115k escrituras en 97% de los frames)
			boolean buildNv21 = nv21Requested || (nowNs - lastNv21Ns >= 1_500_000_000L);
			byte[] nv21Work = null;
			int nv21Len = w * h + (w * h) / 2;
			if (buildNv21) {
				lastNv21Ns = nowNs;
				nv21Requested = false;
				nv21Work = new byte[nv21Len];
			}

			final byte[] yArr = yPlaneArr;
			final byte[] uArr = uPlaneArr;
			final byte[] vArr = vPlaneArr;
			final byte[] dstRgb = workRgb;
			final int uvOutBase = w * h;
			final int maxNv21 = nv21Len - 1;
			final boolean fastStride = !flip180 && yPixStride == 1 && uPixStride == vPixStride;

			// Conversion entera ultra-rapida YUV -> RGB888 100% FUERA de frameLock (0 ms espera en hilo Godot!)
			for (int y = 0; y < h; y++) {
				int sy = flip180 ? (h - 1 - y) : y;
				int yRow = sy * yRowStride;
				int uvHalfY = sy >> 1;
				int uRow = uvHalfY * uRowStride;
				int vRow = uvHalfY * vRowStride;
				int outRow = y * w;
				boolean writeUvRow = buildNv21 && ((y & 1) == 0);
				int nvUvRow = uvOutBase + (y >> 1) * w;

				for (int x = 0; x < w; x++) {
					int sx = fastStride ? x : (flip180 ? (w - 1 - x) : x);
					int yIdx = fastStride ? (yRow + sx) : (yRow + sx * yPixStride);
					if (yIdx >= yLim) yIdx = yLim - 1;
					int uvHalfX = sx >> 1;
					int uIdx = uRow + uvHalfX * uPixStride;
					if (uIdx >= uLim) uIdx = uLim - 1;
					int vIdx = vRow + uvHalfX * vPixStride;
					if (vIdx >= vLim) vIdx = vLim - 1;

					int Y = yArr[yIdx] & 0xFF;
					int U = uArr[uIdx] & 0xFF;
					int V = vArr[vIdx] & 0xFF;

					if (buildNv21) {
						nv21Work[outRow + x] = (byte) Y;
						if (writeUvRow && (x & 1) == 0 && (nvUvRow + x + 1) <= maxNv21) {
							nv21Work[nvUvRow + x] = (byte) V;
							nv21Work[nvUvRow + x + 1] = (byte) U;
						}
					}

					int c = Y - 16;
					if (c < 0) c = 0;
					int d = U - 128;
					int e = V - 128;
					int r = (298 * c + 409 * e + 128) >> 8;
					int g = (298 * c - 100 * d - 208 * e + 128) >> 8;
					int b = (298 * c + 516 * d + 128) >> 8;
					if (r < 0) r = 0; else if (r > 255) r = 255;
					if (g < 0) g = 0; else if (g > 255) g = 255;
					if (b < 0) b = 0; else if (b > 255) b = 255;

					int rgbIdx = (outRow + x) * 3;
					dstRgb[rgbIdx] = (byte) r;
					dstRgb[rgbIdx + 1] = (byte) g;
					dstRgb[rgbIdx + 2] = (byte) b;
				}
			}

			// Intercambio atomico de referencia en < 1 microsegundo (cero contencion con Godot!)
			synchronized (frameLock) {
				byte[] prevReady = readyRgb;
				readyRgb = workRgb;
				workRgb = prevReady;
				outWidth = w;
				outHeight = h;
				if (buildNv21 && nv21Work != null) {
					latestNv21 = nv21Work;
					nv21Width = w;
					nv21Height = h;
				}
			}
			int fc = frameCounter.incrementAndGet();
			if (fc == 1 || !statusText.startsWith("CAM2_LIVE")) {
				statusText = "CAM2_LIVE " + w + "x" + h;
			}
		} catch (Throwable t) {
			statusText = "FRAME_ERR_" + t.getClass().getSimpleName();
			Log.e(TAG, "Error frame Camera2: " + t.getMessage(), t);
		} finally {
			if (img != null) img.close();
		}
	}
}
