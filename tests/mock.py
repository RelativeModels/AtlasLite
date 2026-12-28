from http.server import BaseHTTPRequestHandler, HTTPServer
import json
import zipfile

# Small generated fixtures. No user files are used.
with zipfile.ZipFile("test.docx","w") as doc:
    doc.writestr("word/document.xml","<document><p><t>Atlas</t></p></document>")
with zipfile.ZipFile("test.xlsx","w") as book:
    book.writestr("xl/worksheets/sheet1.xml",'<worksheet><row><c r="A1"><v>Atlas</v></c></row></worksheet>')
stream = "BT /F1 12 Tf 30 100 Td (Atlas) Tj ET"
pdf = "%PDF-1.4\n"
offsets = []
for obj in [
    "/Type /Catalog /Pages 2 0 R",
    "/Type /Pages /Count 1 /Kids [3 0 R]",
    "/Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >>",
    f"/Length {len(stream)} >>\nstream\n{stream}\nendstream",
    "/Type /Font /Subtype /Type1 /BaseFont /Helvetica",
]:
    offsets.append(len(pdf))
    pdf += f"{len(offsets)} 0 obj\n<< {obj}" + ("" if "endstream" in obj else " >>") + "\nendobj\n"
start = len(pdf)
pdf += "xref\n0 6\n0000000000 65535 f \n"
pdf += "".join(f"{n:010} 00000 n \n" for n in offsets)
pdf += f"trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n"
open("test.pdf","wb").write(pdf.encode())

class Ollama(BaseHTTPRequestHandler):
    def do_GET(self):
        assert self.path in ["/api/tags","/api/ps"]
        self.send_response(200)
        self.end_headers()
        self.wfile.write(json.dumps({"models":[{"name":name,"size":size,"details":{"parameter_size":params,"quantization_level":"Q4_K_M"}} for name,size,params in [("gemma3:4b",3300000000,"4.3B"),("llama3.2:8b",6900000000,"8B")]]}).encode())

    def do_POST(self):
        data = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        self.send_response(200)
        self.end_headers()
        if self.path=="/api/show":
            return self.wfile.write(b'{"capabilities":["vision"]}')
        if self.path=="/api/generate":
            return self.wfile.write(b'{"done":true}')
        assert self.path == "/api/chat"
        assert data["model"]=="gemma3:4b"
        assert data["messages"][0]["role"]=="system"
        assert data["messages"][1]["images"] and "Atlas" in data["messages"][1]["content"]
        assert len(data["messages"])==(4 if data["messages"][-1]["content"]=="Next" else 2)
        assert data["think"] is False and data["options"]["num_predict"]==2048
        for text in ["## Hello!\n", "Here’s a **quick summary** of your attachments.\n\n| File | Contents |\n|---|---|\n| Image | Atlas home screen |\n| PDF | Atlas |\n\n> Both files are readable."]:
            self.wfile.write((json.dumps({"message":{"content":text},"done":False})+"\n").encode())
        self.wfile.write(b'{"done":true,"eval_duration":1000000000,"eval_count":40}\n')

HTTPServer(("127.0.0.1",11434),Ollama).serve_forever()
