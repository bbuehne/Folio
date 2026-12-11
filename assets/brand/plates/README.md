# Generated background plates

These two images are AI-generated backgrounds. Folio's logo and file icons are not generated: they are hand-drawn SVGs in
`assets/brand` (ADR 0730). `tools/brand/compose_art.py` puts the real icon on these plates to make the README banner and the
installer splash.

| File | Model | Settings | Prompt |
|---|---|---|---|
| `banner-plate.png` (1536x512) | FLUX.1 [schnell] fp8 (`flux1-schnell-fp8.safetensors`, Apache-2.0), local ComfyUI | 4 steps, cfg 1, euler/simple, seed 20261211, second image of a batch of 2 | abstract wide banner background, soft layered translucent sheets of paper drifting in gentle curves, deep teal gradient with warm amber light glowing from the right, subtle depth of field, minimal, clean, calm, modern product hero background, lots of empty space in the center, no text, no logos |
| `splash-plate.png` (768x512) | same | 4 steps, cfg 1, euler/simple, seed 20261212, first image of a batch of 2 | abstract background, soft layered translucent sheets of paper in gentle curves, deep teal gradient with a warm amber glow at the lower right, minimal, calm, clean, smooth, empty center, no text, no logos |

FLUX.1 [schnell] is released under Apache-2.0 by Black Forest Labs, and its outputs carry no extra usage restrictions.
The model is not shipped and is not a dependency of Folio. See THIRD_PARTY_NOTICES.md.
