# Bricolage Grotesque, embedded subset

- Source: official repository `ateliertriay/bricolage`, commit `84745e5b96261ae5f8c6c856e262fe78d1d6efdd`, file `fonts/ttf/BricolageGrotesque-SemiBold.ttf` (static instance at weight 600, 116,840 bytes).
  SHA-256: `25534ff95de6305903a3f74b237f07d9e32adefec13d0f0a0d99a4b820c6a8cf`
- Licence: `OFL.txt`, from the same commit (SHA-256 `4b5a7d8f37f5602621c8a8d7358a6a2e71317e6c231c661e15aef0275d3e07ba`). SIL OFL 1.1, "Copyright 2022 The Bricolage Grotesque Project Authors", no Reserved Font Name.
- Recipe: `python build-font.py BricolageGrotesque-SemiBold.ttf BricolageGrotesque-kalei.ttf` (needs fontTools). The subset is the one in docs/TRD.md. The source font is not committed; only the subset is.
- The upstream repository also offers a variable font (about 399 KB, TRD); the static 600 instance gives the same drawing without the step that fixes the weight.
