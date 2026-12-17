(values => {
  function find(win) {
    try {
      const d = win.document;
      const fields = ['NAM','HOS','DIR','LOG'].map(k=>d.getElementById('AC_A_SMB_'+k));
      if(fields.every(Boolean) && fields[0].getClientRects().length) return fields;
      for(let i=0;i<win.frames.length;i++){
        const result=find(win.frames[i]);
        if(result)return result;
      }
    } catch {}
  }
  const fields=find(window);
  if(!fields) return 'missing';
  if(fields.some(f=>f.value || f.disabled || f.readOnly)) return 'occupied';
  if(fields.some((f,i)=>f.maxLength>0 && values[i].length>f.maxLength))return 'length';
  fields.forEach((f,i)=>{f.value=values[i]});
  return fields.every((f,i)=>f.value===values[i])?'ok':'check';
})
