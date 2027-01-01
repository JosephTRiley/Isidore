# Stained-glass window

The [NAVIS rose by winchxyz](https://github.com/winchxyz/navis/blob/f2dfa1191a83f64c3b1ecd73d7ef639572547739/index.html#L157-L257) inspired this model. The [MIT notice](NAVIS-LICENSE.txt) accompanies the adaptation. The original draws the design on a disc. Here 212 solid panes sit between lead strips, bronze details and a stone surround. The window and room use meters and Y up.

Build the solution and run the test executable from any working directory. The project copies the inputs alongside the executable.

```powershell
.\Isidore_Tests\bin\x64\Release\Isidore_Test.exe --stained-glass
.\Isidore_Tests\bin\x64\Release\Isidore_Test.exe --stained-glass --preview
.\Isidore_Tests\bin\x64\Release\Isidore_Test.exe --stained-glass --full --gpu
```

The render suite runs the CPU check automatically. The command above runs it in isolation and returns a nonzero exit code on failure. Add `--gpu` to request GPU search on a build with GPU support. An unavailable GPU or fallback fails that request.

The test traces eight pane colors at 460, 540 and 630 nm. Each path must cross both faces, travel 8 mm inside glass of index 1.52, return to air and escape. With realistic glass enabled, the same paths also check Fresnel transmission and bulk absorption. Three more measurements compare the light reaching the floor through the central ruby pane against clear glass with the same refractive index. The nominal transmittances are the RGB values in `window.mtl` sampled in reverse order. They are illustrative.

## Image options

Choose one image option. The normal suite runs only the numerical checks. Images are saved in the current working directory.

| Option | Output | Purpose |
|---|---|---|
| `--preview` | `stained-glass-preview.png` | Quick diagnostic. The basic renderer shows pane identity head-on. With realistic glass the 480 × 384 view shows light on the floor with simplified shading. |
| `--full` | `stained-glass-full.png` | Finished 1080 × 864 room render with textured stone, metal framing, a lit interior and colored shadows. Requires a build with lighting and realistic glass, such as `dev`. |

For the full render, use Release x64 with `--gpu` for faster mesh search. Omit `--gpu` to render on the CPU. The full image traces three wavelengths at each of 2160 × 1728 positions, then averages four spatial samples per pixel in linear light. Soft bloom, corner falloff and a filmic display curve apply only to the PNG. The floor measurements use the exterior lamp alone.
