import asyncio, base64, io
from playwright.async_api import async_playwright
from PIL import Image
FPS=10
async def main():
    async with async_playwright() as p:
        b=await p.chromium.launch(executable_path="/usr/bin/google-chrome",args=["--no-sandbox","--allow-file-access-from-files"])
        pg=await b.new_page(viewport={"width":640,"height":640})
        pg.on("pageerror",lambda e:print("ERR",e))
        pg.on("console",lambda m:print("LOG",m.text) if m.type=="error" else None)
        await pg.goto("file:///tmp/gif/anim.html")
        await pg.wait_for_function("window.ready===true")
        dur=await pg.evaluate("window.DUR")
        n=int(dur*FPS); frames=[]
        for i in range(n):
            d=await pg.evaluate(f"(()=>{{window.frame({i}/{FPS});return document.getElementById('c').toDataURL('image/png')}})()")
            im=Image.open(io.BytesIO(base64.b64decode(d.split(',')[1]))).convert('RGB')
            frames.append(im)
            if i in (10,36,50,56,70): im.save(f"/tmp/gif/f{i}.png")
        await b.close()
    # 共通パレットで軽く
    pal=frames[60].quantize(colors=36,method=Image.MEDIANCUT)
    q=[f.quantize(palette=pal,dither=Image.NONE) for f in frames]
    durs=[int(1000/FPS)]*len(q); durs[-1]=1200
    q[0].save("/tmp/gif/ishindenshin.gif",save_all=True,append_images=q[1:],duration=durs,loop=0,optimize=True,disposal=1)
    print(n,"frames")
asyncio.run(main())
