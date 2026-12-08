"""Run against an isolated, running .NET instance with a known admin password.
Set DOKANTI_TEST_ADMIN_PASSWORD and optionally DOKANTI_TEST_URL.
Creates two disposable owner accounts; never use on production data.
"""
import os, json, uuid, urllib.request, urllib.error, http.cookiejar
BASE=os.environ.get('DOKANTI_TEST_URL','http://localhost:5180')+'/api'
PW=os.environ['DOKANTI_TEST_ADMIN_PASSWORD']

def client(): return urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
def req(c,path,method='GET',data=None,want=200,header=True):
    h={'Content-Type':'application/json'}
    if header: h['X-Dokanti-Request']='1'
    request=urllib.request.Request(BASE+path,data=json.dumps(data).encode() if data is not None else None,method=method,headers=h)
    try: r=c.open(request,timeout=15)
    except urllib.error.HTTPError as e: r=e
    content=r.read(); assert r.status==want,(path,r.status,want,content)
    return json.loads(content) if content else None

admin,a,b,anon=client(),client(),client(),client()
req(anon,'/shop/state',want=401)
req(anon,'/login','POST',{'username':'admin','password':PW},want=403,header=False)
req(admin,'/login','POST',{'username':'admin','password':PW})
req(admin,'/shop/state',want=403)
nonce=uuid.uuid4().hex[:10]; password='Owner-Test!'+nonce
names=['alpha-'+nonce,'beta-'+nonce]
users=[req(admin,'/admin/shops','POST',{'username':u,'shopName':u,'password':password}) for u in names]
for c,u in zip([a,b],names): req(c,'/login','POST',{'username':u,'password':password})
req(a,'/admin/shops',want=403)
sa=req(a,'/shop/state');sb=req(b,'/shop/state');assert sa['state']['shop']==names[0] and sb['state']['shop']==names[1]
shopid=users[0]['id']; settings='/admin/shops/'+shopid+'/settings'
req(a,settings,want=403);req(anon,settings,want=401)
req(a,settings,'POST',{'shopName':'forbidden','newBranch':'forbidden'},want=403)
req(a,'/password','POST',{'currentPassword':password,'newPassword':'OtherPassword!123'},want=403)
req(a,'/admin/shops/'+shopid+'/backup','POST',{},want=403)
admin_settings=req(admin,settings,'POST',{'shopName':'renamed-'+nonce,'newBranch':'second'})
assert len(admin_settings['branches'])==2
assert req(admin,'/admin/shops/'+shopid+'/backup','POST',{})['filename'].endswith('.json')
assert req(a,'/shop/state')['revision']==sa['revision']
sa['state']['shop']='private-'+nonce
sa['state']['branches'].append({'id':str(uuid.uuid4()),'name':'forbidden'})
change={'state':sa['state'],'revision':sa['revision'],'operationId':str(uuid.uuid4())}
assert req(a,'/shop/state','PUT',change)['revision']==sa['revision']+1
assert req(a,'/shop/state','PUT',change)['revision']==sa['revision']+1
actual=req(a,'/shop/state')['state'];assert actual['shop']=='renamed-'+nonce and actual['branches']==admin_settings['branches']
assert req(b,'/shop/state')['state']['shop']==names[1]
change['operationId']=str(uuid.uuid4());req(a,'/shop/state','PUT',change,want=409)
req(admin,'/admin/shops/'+users[0]['id']+'/enabled','POST',{'enabled':False})
req(a,'/shop/state',want=401)
req(a,'/login','POST',{'username':names[0],'password':password},want=401)
req(b,'/shop/state')
print('Account access, separate shop snapshots, idempotence, version conflict and disabling passed.')
