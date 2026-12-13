export async function encodeProof(file:File){
 if(!file.size||file.size>5*1024*1024)throw new Error("Chọn chứng từ không rỗng, tối đa 5 MB.");
 return new Promise<{evidenceFileName:string;evidenceBase64:string}>((resolve,reject)=>{const reader=new FileReader();reader.onload=()=>resolve({evidenceFileName:file.name,evidenceBase64:String(reader.result).split(",")[1]});reader.onerror=()=>reject(new Error("Không đọc được chứng từ."));reader.readAsDataURL(file);});
}
