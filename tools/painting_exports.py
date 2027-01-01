import io, struct
from PIL import Image

def exports(path, include_masks=False, decode=False):
    # Layout produced by tools/pack_texture_utx.py (v115, top mip only).
    stream = io.BytesIO(path.read_bytes())
    def compact():
        first = byte = stream.read(1)[0]
        value, shift = first & 63, 6
        while byte & (64 if shift == 6 else 128):
            byte = stream.read(1)[0]
            value |= (byte & 127) << shift
            shift += 7
        return -value if first & 128 else value
    magic, version, _, count, offset, total, table = struct.unpack('<7I', stream.read(28))
    if (magic, version) != (0x9E2A83C1, 115):
        raise ValueError(path)
    stream.seek(offset)
    names = []
    for _ in range(count):
        n = compact()
        names.append(stream.read(n if n>0 else -2*n).decode('latin1' if n>0 else 'utf-16-le').rstrip(chr(0)))
        stream.read(4)
    stream.seek(table)
    for _ in range(total):
        if (compact(), compact(), stream.read(4)) != (-1, 0, bytes(4)):
            raise ValueError(path)
        name = names[compact()]
        stream.read(4)
        length, pos = compact(), compact()
        resume = stream.tell()
        stream.seek(pos + length - 8)
        w,h = struct.unpack('<ii',stream.read(8))
        if not 0 < w*h <= 16384**2:
            raise ValueError(name)
        if decode:
            masked = name.lower().endswith('_m')
            size = ((w+3)//4)*((h+3)//4)*(16 if masked else 8)
            stream.seek(pos+length-size-8)
            pixels = Image.frombytes('RGBA',(w,h),stream.read(size),'bcn',3 if masked else 1)
            yield name.lower(),pixels.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
        elif include_masks:
            if name.lower().endswith('_m'):
                size = ((w+3)//4)*((h+3)//4)*16
                if size+8 > length:
                    raise ValueError(name)
                stream.seek(pos+length-size-8)
                yield name.lower(), Image.frombytes('RGBA',(w,h),stream.read(size),'bcn',3).getchannel('A')
        else:
            yield name.lower(), f'{w}x{h}'
        stream.seek(resume)



