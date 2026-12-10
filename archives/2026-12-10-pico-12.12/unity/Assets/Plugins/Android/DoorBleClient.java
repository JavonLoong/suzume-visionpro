package com.suzume.door;

import android.Manifest;
import android.app.Activity;
import android.bluetooth.*;
import android.bluetooth.le.*;
import android.content.Context;
import android.content.pm.PackageManager;
import android.os.*;
import java.nio.charset.StandardCharsets;
import java.util.*;
import java.util.concurrent.ConcurrentLinkedQueue;
import java.util.concurrent.atomic.AtomicInteger;

/** Single GATT client; synchronous AtomicInteger session fencing and main-Looper marshaling prevent stale-session notifications. */
public final class DoorBleClient {
    static final UUID SERVICE = UUID.fromString("b4a10001-7d3b-4ad8-9f5e-529f9e3989a1");
    static final UUID REQUEST = UUID.fromString("b4a10002-7d3b-4ad8-9f5e-529f9e3989a1");
    static final UUID REPLY = UUID.fromString("b4a10003-7d3b-4ad8-9f5e-529f9e3989a1");
    static final UUID CCCD = UUID.fromString("00002902-0000-1000-8000-00805f9b34fb");
    static final UUID SERVO_SERVICE = UUID.fromString("e6c10001-541b-4d55-bfd5-99820d014816");
    static final UUID SERVO_REQUEST = UUID.fromString("e6c10002-541b-4d55-bfd5-99820d014816");
    static final UUID SERVO_REPLY = UUID.fromString("e6c10003-541b-4d55-bfd5-99820d014816");
    static final int MTU_REQUEST = 128;
    static final long MTU_FALLBACK_MS = 1500L;
    static final long READY_SETTLE_MS = 50L;
    static final int WRITE_RETRY_LIMIT = 3;
    static final long WRITE_RETRY_DELAY_MS = 40L;

    volatile boolean servo;
    byte[] outgoing;
    int offset;
    int mtuPayload = 20;
    boolean mtuRequested, servicesStarted;

    final Activity activity;
    final Handler handler = new Handler(Looper.getMainLooper());
    final ConcurrentLinkedQueue<String> events = new ConcurrentLinkedQueue<>();
    final AtomicInteger session = new AtomicInteger(0);

    BluetoothAdapter adapter;
    BluetoothLeScanner scanner;
    ScanCallback scan;
    BluetoothDevice currentDevice;
    boolean gatt133Retried;
    volatile BluetoothGatt gatt;
    BluetoothGattCharacteristic request, reply;
    volatile boolean ready, writing;
    int liveSid, scanEpoch, writeEpoch, connectEpoch;

    public DoorBleClient(Activity activity) { this.activity = activity; }

    public String poll() {
        String event = events.poll();
        return event == null ? "" : event;
    }

    void emit(int sid, String type, String value) {
        if (sid <= 0 || sid != session.get()) return;
        if (events.size() > 256) {
            events.clear();
            events.add(sid + "|error|overflow");
        } else {
            events.add(sid + "|" + type + "|" + value);
        }
    }

    boolean permitted() {
        if (Build.VERSION.SDK_INT >= 31) {
            return activity.checkSelfPermission(Manifest.permission.BLUETOOTH_SCAN) == PackageManager.PERMISSION_GRANTED
                && activity.checkSelfPermission(Manifest.permission.BLUETOOTH_CONNECT) == PackageManager.PERMISSION_GRANTED;
        }
        return activity.checkSelfPermission(Manifest.permission.ACCESS_FINE_LOCATION) == PackageManager.PERMISSION_GRANTED;
    }

    public int start(final String address) {
        final int sid = session.incrementAndGet();
        events.clear();
        handler.post(() -> startOnMain(sid, address));
        return sid;
    }

    void startOnMain(final int sid, String address) {
        if (sid != session.get()) return;
        closeOnMain();
        liveSid = sid;
        gatt133Retried = false;
        try {
            if (!permitted()) { fail(sid, "permission"); return; }
            BluetoothManager manager = (BluetoothManager) activity.getSystemService(Context.BLUETOOTH_SERVICE);
            adapter = manager == null ? null : manager.getAdapter();
            if (adapter == null || !adapter.isEnabled()) { fail(sid, "bluetooth_off"); return; }
            if (address != null && !address.isEmpty()) {
                if (!BluetoothAdapter.checkBluetoothAddress(address)) { fail(sid, "address"); return; }
                connect(adapter.getRemoteDevice(address), sid);
                return;
            }
            beginScan(sid, false);
        } catch (Exception e) {
            fail(sid, "start_" + e.getClass().getSimpleName());
        }
    }

    // The deployed PICO has previously timed out on service-filtered discovery.
    // Try a bounded software-filtered scan as well; always validate the actual
    // GATT service/characteristics before subscribing or querying. No MAC is baked in.
    void beginScan(final int sid, final boolean compatibility) {
        if (sid != session.get() || sid != liveSid) return;
        stopScan();
        final int epoch = scanEpoch;
        scanner = adapter.getBluetoothLeScanner();
        if (scanner == null) { fail(sid, "scanner"); return; }
        scan = new ScanCallback() {
            @Override public void onScanResult(int type, final ScanResult result) {
                handler.post(() -> {
                    if (sid != session.get() || sid != liveSid || epoch != scanEpoch || gatt != null || result == null) return;
                    ScanRecord record = result.getScanRecord();
                    if (record == null) return;
                    List<ParcelUuid> services = record.getServiceUuids();
                    boolean knownService = services != null && (services.contains(new ParcelUuid(SERVICE)) || services.contains(new ParcelUuid(SERVO_SERVICE)));
                    boolean knownName = "SuzumeDoor-001".equals(record.getDeviceName()) || "ServoDesk-001".equals(record.getDeviceName());
                    if (!knownService && !knownName) return;
                    stopScan();
                    connect(result.getDevice(), sid);
                });
            }
            @Override public void onScanFailed(final int code) {
                handler.post(() -> {
                    if (sid == session.get() && sid == liveSid && epoch == scanEpoch) {
                        if (!compatibility) {
                            try { beginScan(sid, true); } catch (Exception e) { fail(sid, "scan_fallback"); }
                        } else {
                            fail(sid, "scan_" + code);
                        }
                    }
                });
            }
        };
        List<ScanFilter> filters = compatibility ? Collections.emptyList() : Arrays.asList(
            new ScanFilter.Builder().setServiceUuid(new ParcelUuid(SERVO_SERVICE)).build(),
            new ScanFilter.Builder().setDeviceName("ServoDesk-001").build(),
            new ScanFilter.Builder().setServiceUuid(new ParcelUuid(SERVICE)).build(),
            new ScanFilter.Builder().setDeviceName("SuzumeDoor-001").build());
        scanner.startScan(filters, new ScanSettings.Builder().setScanMode(ScanSettings.SCAN_MODE_LOW_LATENCY).build(), scan);
        emit(sid, "state", "scanning");
        handler.postDelayed(() -> {
            if (sid == session.get() && sid == liveSid && epoch == scanEpoch && gatt == null && scan != null) {
                if (compatibility) fail(sid, "scan_timeout");
                else {
                    try { beginScan(sid, true); } catch (Exception e) { fail(sid, "scan_fallback"); }
                }
            }
        }, 6000);
    }

    void connect(BluetoothDevice device, final int sid) {
        if (sid != session.get() || sid != liveSid) return;
        try {
            currentDevice = device;
            emit(sid, "device", device.getAddress());
            emit(sid, "state", "connecting");
            mtuPayload = 20;
            mtuRequested = false;
            servicesStarted = false;
            final int cEpoch = ++connectEpoch;
            gatt = device.connectGatt(activity, false, createCallback(sid), BluetoothDevice.TRANSPORT_LE, BluetoothDevice.PHY_LE_1M_MASK, handler);
            if (gatt == null) { fail(sid, "connect"); return; }
            handler.postDelayed(() -> {
                if (sid == session.get() && sid == liveSid && cEpoch == connectEpoch && !ready) fail(sid, "connect_timeout");
            }, 15000);
        } catch (Exception e) {
            fail(sid, "connect_" + e.getClass().getSimpleName());
        }
    }

    void fail(int sid, String reason) {
        if (sid != session.get() || sid != liveSid) return;
        closeOnMain();
        emit(sid, "error", reason);
    }

    void stopScan() {
        scanEpoch++;
        if (scanner != null && scan != null) {
            try { scanner.stopScan(scan); } catch (Exception ignored) {}
        }
        scan = null;
        scanner = null;
    }

    void closeOnMain() {
        liveSid = 0;
        ready = false;
        writing = false;
        mtuRequested = false;
        servicesStarted = false;
        mtuPayload = 20;
        outgoing = null;
        offset = 0;
        writeEpoch++;
        connectEpoch++;
        currentDevice = null;
        gatt133Retried = false;
        stopScan();
        BluetoothGatt old = gatt;
        gatt = null;
        request = reply = null;
        if (old != null) {
            try { old.disconnect(); } catch (Exception ignored) {}
            final BluetoothGatt closing = old;
            handler.postDelayed(() -> {
                try { closing.close(); } catch (Exception ignored) {}
            }, 150L);
        }
    }

    public void close() {
        session.incrementAndGet();
        events.clear();
        handler.post(this::closeOnMain);
    }

    boolean validLine(String line) {
        if (line == null) return false;
        if (servo) return DoorServoWire.accepts(line);
        return line.matches("[QOCS],[1-9][0-9]{0,4}\\n") && line.length() <= 20;
    }

    public boolean send(final String line) {
        return send(session.get(), line);
    }

    public boolean send(final int sid, final String line) {
        if (sid <= 0 || sid != session.get() || !ready || gatt == null || writing || !validLine(line)) return false;
        final BluetoothGatt connection = gatt;
        writing = true;
        handler.post(() -> {
            if (sid != session.get() || sid != liveSid || connection != gatt || !ready || request == null || !validLine(line)) {
                if (sid == liveSid) writing = false;
                return;
            }
            outgoing = line.getBytes(StandardCharsets.US_ASCII);
            offset = 0;
            final int wEpoch = ++writeEpoch;
            writeChunk(sid, connection, wEpoch, 0);
        });
        return true;
    }

    void writeChunk(final int sid, final BluetoothGatt connection, final int wEpoch, final int attempt) {
        if (sid != session.get() || sid != liveSid || connection != gatt || wEpoch != writeEpoch || !ready || request == null || outgoing == null) {
            if (sid == liveSid && wEpoch == writeEpoch) writing = false;
            return;
        }
        try {
            int chunkSize = Math.max(20, mtuPayload);
            int end = Math.min(outgoing.length, offset + chunkSize);
            byte[] data = Arrays.copyOfRange(outgoing, offset, end);
            boolean accepted;
            if (Build.VERSION.SDK_INT >= 33) {
                accepted = connection.writeCharacteristic(request, data, BluetoothGattCharacteristic.WRITE_TYPE_DEFAULT) == BluetoothStatusCodes.SUCCESS;
            } else {
                request.setWriteType(BluetoothGattCharacteristic.WRITE_TYPE_DEFAULT);
                request.setValue(data);
                accepted = connection.writeCharacteristic(request);
            }
            if (accepted) {
                offset = end;
            } else if (attempt < WRITE_RETRY_LIMIT) {
                handler.postDelayed(() -> writeChunk(sid, connection, wEpoch, attempt + 1), WRITE_RETRY_DELAY_MS);
            } else {
                fail(sid, "write_rejected");
            }
        } catch (Exception e) {
            fail(sid, "write_" + e.getClass().getSimpleName());
        }
    }

    void startDiscoverServices(int sid, BluetoothGatt g) {
        if (sid != session.get() || sid != liveSid || g != gatt || servicesStarted) return;
        servicesStarted = true;
        try {
            if (!g.discoverServices()) fail(sid, "services_start");
        } catch (Exception e) {
            fail(sid, "services");
        }
    }

    void handleConnectionStateChange(final int sid, final BluetoothGatt g, int status, int state) {
        if (sid != session.get() || sid != liveSid || g != gatt) return;
        if (status != BluetoothGatt.GATT_SUCCESS || state == BluetoothProfile.STATE_DISCONNECTED) {
            if (!ready && status == 133 && !gatt133Retried && currentDevice != null) {
                gatt133Retried = true;
                gatt = null;
                request = reply = null;
                mtuRequested = false;
                servicesStarted = false;
                try { g.disconnect(); } catch (Exception ignored) {}
                handler.postDelayed(() -> {
                    try { g.close(); } catch (Exception ignored) {}
                }, 150L);
                emit(sid, "state", "connecting");
                final BluetoothDevice dev = currentDevice;
                handler.postDelayed(() -> {
                    if (sid == session.get() && sid == liveSid && !ready && gatt == null) connect(dev, sid);
                }, 300L);
                return;
            }
            fail(sid, "disconnected_" + status);
            return;
        }
        if (state == BluetoothProfile.STATE_CONNECTED) {
            if (servicesStarted || mtuRequested) return;
            mtuRequested = true;
            try { g.requestConnectionPriority(BluetoothGatt.CONNECTION_PRIORITY_HIGH); } catch (Exception ignored) {}
            boolean requested = false;
            try { requested = g.requestMtu(MTU_REQUEST); } catch (Exception ignored) {}
            if (!requested) {
                startDiscoverServices(sid, g);
            } else {
                handler.postDelayed(() -> {
                    if (sid != session.get() || sid != liveSid || g != gatt || servicesStarted) return;
                    startDiscoverServices(sid, g);
                }, MTU_FALLBACK_MS);
            }
        }
    }

    void handleMtuChanged(int sid, BluetoothGatt g, int mtu, int status) {
        if (sid != session.get() || sid != liveSid || g != gatt) return;
        if (!writing) {
            mtuPayload = (status == BluetoothGatt.GATT_SUCCESS && mtu >= 23) ? Math.min(mtu - 3, 244) : 20;
        }
        if (!servicesStarted) startDiscoverServices(sid, g);
    }

    void handleServicesDiscovered(int sid, BluetoothGatt g, int status) {
        if (sid != session.get() || sid != liveSid || g != gatt) return;
        try {
            BluetoothGattService service = g.getService(SERVO_SERVICE);
            servo = service != null;
            if (service == null) service = g.getService(SERVICE);
            if (status != BluetoothGatt.GATT_SUCCESS || service == null) { fail(sid, "service_missing"); return; }
            request = service.getCharacteristic(servo ? SERVO_REQUEST : REQUEST);
            reply = service.getCharacteristic(servo ? SERVO_REPLY : REPLY);
            if (request == null || reply == null
                || (request.getProperties() & BluetoothGattCharacteristic.PROPERTY_WRITE) == 0
                || (reply.getProperties() & BluetoothGattCharacteristic.PROPERTY_NOTIFY) == 0) {
                fail(sid, "characteristics");
                return;
            }
            BluetoothGattDescriptor descriptor = reply.getDescriptor(CCCD);
            if (descriptor == null || !g.setCharacteristicNotification(reply, true)) { fail(sid, "notify_start"); return; }
            boolean accepted;
            if (Build.VERSION.SDK_INT >= 33) {
                accepted = g.writeDescriptor(descriptor, BluetoothGattDescriptor.ENABLE_NOTIFICATION_VALUE) == BluetoothStatusCodes.SUCCESS;
            } else {
                descriptor.setValue(BluetoothGattDescriptor.ENABLE_NOTIFICATION_VALUE);
                accepted = g.writeDescriptor(descriptor);
            }
            if (!accepted) fail(sid, "subscribe_rejected");
        } catch (Exception e) {
            fail(sid, "subscribe_" + e.getClass().getSimpleName());
        }
    }

    void handleDescriptorWrite(final int sid, final BluetoothGatt g, UUID descriptorUuid, int status) {
        if (sid != session.get() || sid != liveSid || g != gatt || !CCCD.equals(descriptorUuid)) return;
        if (status != BluetoothGatt.GATT_SUCCESS) { fail(sid, "subscribe_" + status); return; }
        final boolean isServo = servo;
        handler.postDelayed(() -> {
            if (sid != session.get() || sid != liveSid || g != gatt) return;
            ready = true;
            emit(sid, "ready", isServo ? "servo" : "legacy");
        }, READY_SETTLE_MS);
    }

    void handleCharacteristicWrite(int sid, BluetoothGatt g, int status) {
        if (sid != session.get() || sid != liveSid || g != gatt) return;
        if (status != BluetoothGatt.GATT_SUCCESS) { fail(sid, "write_" + status); return; }
        if (outgoing != null && offset < outgoing.length) {
            writeChunk(sid, g, writeEpoch, 0);
            return;
        }
        outgoing = null;
        writing = false;
        emit(sid, "written", "");
    }

    void received(int sid, BluetoothGatt g, UUID charUuid, byte[] value) {
        if (sid != session.get() || sid != liveSid || g != gatt || !ready || value == null) return;
        if (!(servo ? SERVO_REPLY : REPLY).equals(charUuid)) return;
        for (byte b : value) {
            int u = b & 0xFF;
            if ((u < 32 && u != 10 && u != 13) || u > 126) {
                fail(sid, "non_ascii");
                return;
            }
        }
        emit(sid, "data", new String(value, StandardCharsets.US_ASCII));
    }

    BluetoothGattCallback createCallback(final int sid) {
        return new BluetoothGattCallback() {
            @Override public void onConnectionStateChange(final BluetoothGatt g, final int status, final int state) {
                handler.post(() -> handleConnectionStateChange(sid, g, status, state));
            }
            @Override public void onMtuChanged(final BluetoothGatt g, final int mtu, final int status) {
                handler.post(() -> handleMtuChanged(sid, g, mtu, status));
            }
            @Override public void onServicesDiscovered(final BluetoothGatt g, final int status) {
                handler.post(() -> handleServicesDiscovered(sid, g, status));
            }
            @Override public void onDescriptorWrite(final BluetoothGatt g, final BluetoothGattDescriptor d, final int status) {
                final UUID descriptorUuid = d == null ? null : d.getUuid();
                handler.post(() -> handleDescriptorWrite(sid, g, descriptorUuid, status));
            }
            @Override public void onCharacteristicWrite(final BluetoothGatt g, final BluetoothGattCharacteristic c, final int status) {
                handler.post(() -> handleCharacteristicWrite(sid, g, status));
            }
            @Override public void onCharacteristicChanged(final BluetoothGatt g, final BluetoothGattCharacteristic c) {
                if (Build.VERSION.SDK_INT < 33) {
                    byte[] raw = c == null ? null : c.getValue();
                    final byte[] copy = raw == null ? null : Arrays.copyOf(raw, raw.length);
                    final UUID charUuid = c == null ? null : c.getUuid();
                    handler.post(() -> received(sid, g, charUuid, copy));
                }
            }
            @Override public void onCharacteristicChanged(final BluetoothGatt g, final BluetoothGattCharacteristic c, final byte[] value) {
                final byte[] copy = value == null ? null : Arrays.copyOf(value, value.length);
                final UUID charUuid = c == null ? null : c.getUuid();
                handler.post(() -> received(sid, g, charUuid, copy));
            }
        };
    }
}
