#!/usr/bin/env python3
"""Reads a GpxSkiTracker motion log (*.acclog) and prints a summary or writes it as CSV.

The binary layout is documented in Accel/AccelLogFormat.cs.

    python accread.py track_2026-11-12_08_00_00.acclog                  # summary
    python accread.py track_2026-11-12_08_00_00.acclog -o samples.csv   # CSV with UTC time, g and degrees/second
"""
import argparse
import csv
import datetime
import math
import statistics
import struct
import sys

HEADER = struct.Struct('<4sBBHqHHBBHHHHH')       # 32 bytes
FILTERS = {0: 'none (raw readings)', 1: 'box', 2: 'triangular'}
DOTNET_EPOCH = datetime.datetime(1, 1, 1)
SYNC = 0xFF
NAN = float('nan')


def read_log(path):
    with open(path, 'rb') as handle:
        data = handle.read()

    if len(data) < HEADER.size:
        raise ValueError('file is shorter than the 32 byte header')

    (magic, version, flags, header_size, base_ticks, input_centi, output_centi, filter_id, _reserved,
     units_per_g, min_interval, report_interval, gyro_units, gyro_interval) = HEADER.unpack_from(data, 0)
    if magic != b'ACCL' or version != 2 or header_size != HEADER.size or units_per_g == 0:
        raise ValueError('not an ACCL v2 log')

    has_std = bool(flags & 1)
    has_gyro = bool(flags & 2)
    if has_gyro and gyro_units == 0:
        raise ValueError('gyroscope flag set without units')

    # payload: accel mean, [accel std], [gyro mean, [gyro std]], each three 16 bit values
    fields = ['<hhh']
    if has_std:
        fields.append('HHH')
    if has_gyro:
        fields.append('hhh')
        if has_std:
            fields.append('HHH')
    layout = struct.Struct('<' + ''.join(f.lstrip('<') for f in fields))
    record_size = 1 + layout.size

    header = {
        'base_utc': DOTNET_EPOCH + datetime.timedelta(microseconds=base_ticks // 10),
        'input_hz': input_centi / 100.0,
        'output_hz': output_centi / 100.0,
        'filter': FILTERS.get(filter_id, 'unknown (%d)' % filter_id),
        'has_std': has_std,
        'has_gyro': has_gyro,
        'sensor_min_interval_ms': min_interval,
        'sensor_interval_ms': report_interval,
        'gyro_interval_ms': gyro_interval,
        'record_size': record_size,
    }

    accel_scale = 1.0 / units_per_g
    gyro_scale = 1.0 / gyro_units if has_gyro else 0.0

    def signed(value, scale):
        return NAN if value == -32768 else value * scale

    def unsigned(value, scale):
        return NAN if value == 65535 else value * scale

    records = []
    position = HEADER.size
    time_ms = 0
    syncs = 0
    while position < len(data):
        if data[position] == SYNC:
            if position + 5 > len(data):
                break
            time_ms = struct.unpack_from('<i', data, position + 1)[0]
            position += 5
            syncs += 1
            continue
        if position + record_size > len(data):
            break
        time_ms += data[position]
        values = list(layout.unpack_from(data, position + 1))
        row = [time_ms]
        cursor = 0
        row += [signed(v, accel_scale) for v in values[cursor:cursor + 3]]
        cursor += 3
        if has_std:
            row += [unsigned(v, accel_scale) for v in values[cursor:cursor + 3]]
            cursor += 3
        if has_gyro:
            row += [signed(v, gyro_scale) for v in values[cursor:cursor + 3]]
            cursor += 3
            if has_std:
                row += [unsigned(v, gyro_scale) for v in values[cursor:cursor + 3]]
        records.append(row)
        position += record_size

    header['trailing'] = len(data) - position
    header['syncs'] = syncs
    return header, records


def columns_for(header):
    columns = ['time_ms', 'utc', 'x_g', 'y_g', 'z_g']
    if header['has_std']:
        columns += ['std_x_g', 'std_y_g', 'std_z_g']
    if header['has_gyro']:
        columns += ['gyro_x_dps', 'gyro_y_dps', 'gyro_z_dps']
        if header['has_std']:
            columns += ['gyro_std_x_dps', 'gyro_std_y_dps', 'gyro_std_z_dps']
    return columns


def print_summary(header, records):
    print('Base time (UTC):   %s' % header['base_utc'].isoformat())
    print('Accelerometer:     %.2f Hz (report interval %d ms, minimum %d ms)' % (
        header['input_hz'], header['sensor_interval_ms'], header['sensor_min_interval_ms']))
    print('Gyroscope:         %s' % ('report interval %d ms' % header['gyro_interval_ms'] if header['has_gyro'] else 'not logged'))
    print('Record rate:       %.2f Hz, filter: %s, std stored: %s, %d bytes/record' % (
        header['output_hz'], header['filter'], 'yes' if header['has_std'] else 'no', header['record_size']))
    print('Records:           %d (%d sync items%s)' % (
        len(records), header['syncs'], ', %d trailing bytes of a cut-off item' % header['trailing'] if header['trailing'] else ''))
    if len(records) < 2:
        return

    times = [row[0] for row in records]
    steps = [b - a for a, b in zip(times, times[1:])]
    typical = statistics.median(steps)
    gaps = [(a, b) for a, b in zip(times, times[1:]) if b - a > 2.5 * typical]
    print('Time span:         %.1f s (%s .. %s)' % (
        (times[-1] - times[0]) / 1000.0,
        (header['base_utc'] + datetime.timedelta(milliseconds=times[0])).isoformat(),
        (header['base_utc'] + datetime.timedelta(milliseconds=times[-1])).isoformat()))
    print('Median spacing:    %.1f ms (%.2f Hz)' % (typical, 1000.0 / typical if typical else 0))
    print('Gaps > 2.5x:       %d' % len(gaps))
    for start, end in gaps[:10]:
        print('   %.1f s -> %.1f s (%.1f s missing)' % (start / 1000.0, end / 1000.0, (end - start) / 1000.0))

    axes = [('accel x', 1, 'g'), ('accel y', 2, 'g'), ('accel z', 3, 'g')]
    if header['has_gyro']:
        base = 4 + (3 if header['has_std'] else 0)
        axes += [('gyro x', base, 'deg/s'), ('gyro y', base + 1, 'deg/s'), ('gyro z', base + 2, 'deg/s')]
        missing = sum(1 for row in records if math.isnan(row[base]))
        print('Gyro missing in:   %d of %d records' % (missing, len(records)))
    for name, column, unit in axes:
        values = [row[column] for row in records if not math.isnan(row[column])]
        if values:
            print('Mean %-8s      %+.4f %s (min %+.3f, max %+.3f)' % (name, statistics.fmean(values), unit, min(values), max(values)))


def write_csv(header, records, destination):
    writer = csv.writer(destination, lineterminator='\n')
    writer.writerow(columns_for(header))
    for row in records:
        utc = header['base_utc'] + datetime.timedelta(milliseconds=row[0])
        cells = [row[0], utc.strftime('%Y-%m-%dT%H:%M:%S.%f')[:-3] + 'Z']
        cells += ['' if math.isnan(value) else '%.5f' % value for value in row[1:]]
        writer.writerow(cells)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('log', help='path to the .acclog file exported from the app')
    parser.add_argument('-o', '--output', help='write CSV to this file ("-" for stdout) instead of printing a summary')
    args = parser.parse_args()

    header, records = read_log(args.log)
    if args.output is None:
        print_summary(header, records)
    elif args.output == '-':
        write_csv(header, records, sys.stdout)
    else:
        with open(args.output, 'w', newline='') as handle:
            write_csv(header, records, handle)
        print('wrote %d rows to %s' % (len(records), args.output))


if __name__ == '__main__':
    main()
