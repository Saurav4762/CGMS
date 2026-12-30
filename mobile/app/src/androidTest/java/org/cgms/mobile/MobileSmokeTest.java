package org.cgms.mobile;

import android.app.Activity;
import android.app.Instrumentation;
import android.content.Intent;
import android.os.Bundle;
import android.webkit.WebView;

import java.util.concurrent.CompletableFuture;
import java.util.concurrent.TimeUnit;

public final class MobileSmokeTest extends Instrumentation {
    @Override
    public void onCreate(Bundle arguments) {
        super.onCreate(arguments);
        start();
    }

    @Override
    public void onStart() {
        Bundle result = new Bundle();
        try {
            CgmsEndpoint endpoint = new CgmsEndpoint(BuildConfig.CGMS_URL);
            check(endpoint.owns(BuildConfig.CGMS_URL), "Demo origin is allowed.");
            check(!endpoint.owns("https://example.org/"), "Other origins are rejected for in-app navigation.");
            check(!endpoint.owns("http://127.0.0.1:5177/"), "A different port is rejected.");
            check(endpoint.workspace("north-campus").endsWith("/org/north-campus/"), "Organization URL is retained.");
            try {
                endpoint.workspace("../");
                throw new AssertionError("Invalid organization slug was accepted.");
            } catch (IllegalArgumentException expected) {
                // Invalid organization slugs must never change the destination.
            }

            Intent launch = new Intent(Intent.ACTION_MAIN)
                .setClassName(getTargetContext(), MainActivity.class.getName())
                .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
            Activity activity = startActivitySync(launch);
            WebView web = activity.getWindow().getDecorView().findViewWithTag("cgms-web-view");
            check(web != null, "The CGMS WebView is present.");

            await(web, "Boolean(document.querySelector('#demo-accounts-heading'))", "Demo sign-in did not load.");
            check(evaluate(web, "(() => {const button = [...document.querySelectorAll('button')].find(b => " +
                "b.textContent.trim() === 'System Administrator'); if (!button) return false; button.click(); return true;})()"),
                "The demo administrator account was selectable.");
            await(web, "Boolean([...document.querySelectorAll('h1')].find(h => h.textContent.trim() === 'User management'))",
                "The administrator dashboard did not load after sign-in.");
            check(evaluate(web, "document.documentElement.scrollWidth <= document.documentElement.clientWidth"),
                "The dashboard fits the device width.");
            check(evaluate(web, "(() => {const button = document.querySelector('.workspace-menu-button'); " +
                "if (!button) return false; button.click(); return true;})()"), "The mobile navigation control is available.");
            await(web, "document.querySelector('.admin-shell')?.dataset.drawerOpen === 'true'", "The mobile drawer did not open.");
            result.putString("stream", "\nPASS: Android WebView loaded CGMS, signed in as demo administrator, and opened mobile navigation.\n");
            finish(Activity.RESULT_OK, result);
        } catch (Exception | AssertionError error) {
            result.putString("stream", "\nFAIL: " + error + "\n");
            finish(Activity.RESULT_CANCELED, result);
        }
    }

    private boolean evaluate(WebView web, String expression) throws Exception {
        CompletableFuture<String> value = new CompletableFuture<>();
        runOnMainSync(() -> web.evaluateJavascript(expression, value::complete));
        return "true".equals(value.get(3, TimeUnit.SECONDS));
    }

    private void await(WebView web, String expression, String failure) throws Exception {
        long deadline = System.nanoTime() + TimeUnit.SECONDS.toNanos(18);
        while (System.nanoTime() < deadline) {
            if (evaluate(web, expression)) return;
            Thread.sleep(200);
        }
        throw new AssertionError(failure);
    }

    private static void check(boolean assertion, String description) {
        if (!assertion) throw new AssertionError(description);
    }
}
