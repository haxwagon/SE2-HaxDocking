"""Material order also defines the byte IDs in HLI2."""
materials={
 'PaintedMetalColorable':'be89c5c3-25ce-42e9-93f9-72ba32c3d8a7',
 'PaintedMetalDarker':'cb933a73-bce4-4224-a7d8-c5083935dac8',
 'PaintedMetalGrey':'9db1117a-b2a1-4fa1-a536-19a35139c3fc',
 'PaintedMetalYellow':'d74fe97a-dbf1-4b0f-8e1b-90f6fa3b1b27',
 'Chrome':'3312f76c-b118-4616-bd95-adfb9b59a996',
 'EmissiveWhite':'8ffced10-c911-4a5a-921f-075ee31ca2cc'}

def palette(material,object_name):
    # Only the mating head gets connector yellow. Gaskets, lamps, bolts and
    # the inner steel wear surfaces retain their contrasting finishes.
    if object_name.split('.')[0] in {'Front crown','Transfer band','Capture dog','Latch band','Dog'}:
        return 'PaintedMetalYellow'
    if not material:return 'PaintedMetalColorable'
    r,g,b=material.diffuse_color[:3]
    if material.name.startswith('Status'):return 'EmissiveWhite'
    if r>g*1.4 and r>.4:return 'PaintedMetalYellow'
    if 'steel' in material.name.lower() and r>.2:return 'Chrome'
    if max(r,g,b)<.24:return 'PaintedMetalDarker'
    if b>r*1.7 or g<.45:return 'PaintedMetalGrey'
    return 'PaintedMetalColorable'
