"""Optional UI smoke test against isolated running .NET instance. Requires Playwright Chromium.
Set DOKANTI_TEST_ADMIN_PASSWORD. Creates a disposable shop. Not a production test.
"""
import os, uuid
from playwright.sync_api import sync_playwright
base=os.environ.get('DOKANTI_TEST_URL','http://localhost:5180');password=os.environ['DOKANTI_TEST_ADMIN_PASSWORD'];nonce=uuid.uuid4().hex[:10];owner='shop-'+nonce;ownerpass='Owner-Test!'+nonce
with sync_playwright() as p:
    browser=p.chromium.launch();context=browser.new_context(viewport={'width':1366,'height':900});page=context.new_page();errors=[];page.on('pageerror',lambda e:errors.append(str(e)))
    def login(name,pw):
        page.locator('#loginForm [name=username]').fill(name);page.locator('#loginForm [name=password]').fill(pw);page.locator('#loginForm button').click()
    page.goto(base);login('admin',password);f=page.locator('#createShop');f.locator('[name=shopName]').fill('متجر اختبار');f.locator('[name=username]').fill(owner);f.locator('[name=password]').fill(ownerpass);f.locator('button').click();page.get_by_text(owner,exact=True).wait_for();page.locator('#adminLogout').click();login(owner,ownerpass)
    page.locator('[data-action=go][data-id=products]').first.click();f=page.locator('#productForm');f.locator('[name=name]').fill('عصير');f.locator('[name=barcode]').fill('123');f.locator('[name=cost]').fill('2');f.locator('[name=price]').fill('3');f.locator('[name=stock]').fill('100');f.locator('button[type=submit]').click();page.get_by_text('100 حبة').wait_for();page.get_by_text('● متصل · محفوظ على الخادم',exact=True).wait_for()
    page.locator('[data-action=go][data-id=pos]').first.click();page.locator('#search').fill('123');page.locator('#search').press('Enter');page.locator('[data-action=sell]').click();page.get_by_text('تم حفظ الفاتورة على الخادم').wait_for()
    context.set_offline(True);page.locator('[data-action=add]').first.click();page.locator('[data-action=sell]').click();page.get_by_text('تم الحفظ على الجهاز بانتظار الاتصال بالخادم').wait_for();context.set_offline(False);page.get_by_text('● متصل · محفوظ على الخادم',exact=True).wait_for();page.locator('[data-action=go][data-id=home]').first.click();page.get_by_text('6.00 ₪',exact=True).first.wait_for();assert not errors,errors;print('UI and offline sale in authenticated tab passed');browser.close()
