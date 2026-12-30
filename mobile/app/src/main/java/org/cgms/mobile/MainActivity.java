package org.cgms.mobile;

import android.app.Activity;
import android.app.AlertDialog;
import android.app.DownloadManager;
import android.content.ActivityNotFoundException;
import android.content.Context;
import android.content.Intent;
import android.graphics.Color;
import android.graphics.Typeface;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Environment;
import android.text.InputType;
import android.view.ViewGroup;
import android.view.WindowInsets;
import android.webkit.CookieManager;
import android.webkit.URLUtil;
import android.webkit.ValueCallback;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceError;
import android.webkit.WebResourceRequest;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.widget.Toast;
import android.window.OnBackInvokedDispatcher;

import java.util.Arrays;
import java.util.Locale;

public final class MainActivity extends Activity {
    private static final int PICK_FILE = 1;
    private static final String ORGANIZATION = "organization";
    private final CgmsEndpoint endpoint = new CgmsEndpoint(BuildConfig.CGMS_URL);
    private WebView webView;
    private ValueCallback<Uri[]> pendingFile;

    @Override
    public void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);

        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setBackgroundColor(Color.WHITE);
        root.setOnApplyWindowInsetsListener((view, insets) -> {
            if (Build.VERSION.SDK_INT >= 30) {
                var safeArea = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
                view.setPadding(safeArea.left, safeArea.top, safeArea.right, safeArea.bottom);
            }
            return insets;
        });
        if (Build.VERSION.SDK_INT < 35) root.setFitsSystemWindows(true);

        LinearLayout header = new LinearLayout(this);
        header.setGravity(android.view.Gravity.CENTER_VERTICAL);
        header.setPadding(dp(16), 0, dp(8), 0);
        header.setBackgroundColor(Color.rgb(13, 35, 68));
        TextView title = new TextView(this);
        title.setText(R.string.app_title);
        title.setTextColor(Color.WHITE);
        title.setTextSize(18);
        title.setTypeface(null, Typeface.BOLD);
        header.addView(title, new LinearLayout.LayoutParams(0, -2, 1));
        Button switchOrganization = new Button(this);
        switchOrganization.setText(R.string.organization);
        switchOrganization.setContentDescription(getString(R.string.switch_organization));
        switchOrganization.setOnClickListener(view -> showOrganizationPicker());
        header.addView(switchOrganization);
        root.addView(header, new LinearLayout.LayoutParams(-1, dp(52)));

        webView = new WebView(this);
        webView.setTag("cgms-web-view");
        root.addView(webView, new LinearLayout.LayoutParams(-1, 0, 1));
        setContentView(root);
        root.requestApplyInsets();
        configureWebView();
        if (Build.VERSION.SDK_INT >= 33) {
            getOnBackInvokedDispatcher().registerOnBackInvokedCallback(
                OnBackInvokedDispatcher.PRIORITY_DEFAULT, this::goBack);
        }
        openWorkspace(getPreferences(MODE_PRIVATE).getString(ORGANIZATION, ""));
    }

    @android.annotation.SuppressLint("SetJavaScriptEnabled")
    private void configureWebView() {
        WebSettings settings = webView.getSettings();
        settings.setJavaScriptEnabled(true);
        settings.setDomStorageEnabled(true);
        settings.setAllowFileAccess(false);
        settings.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
        CookieManager.getInstance().setAcceptThirdPartyCookies(webView, false);
        webView.setWebViewClient(new WebViewClient() {
            @Override
            public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                String target = request.getUrl().toString();
                if (endpoint.owns(target)) return false;
                if (request.isForMainFrame() && request.hasGesture() && "https".equals(request.getUrl().getScheme())) {
                    openInBrowser(request.getUrl());
                }
                return true;
            }

            @Override
            public void onReceivedError(WebView view, WebResourceRequest request, WebResourceError error) {
                if (request.isForMainFrame() && endpoint.owns(request.getUrl().toString())) {
                    new AlertDialog.Builder(MainActivity.this)
                        .setTitle("CGMS is unavailable")
                        .setMessage(BuildConfig.DEBUG ? "Start the CGMS Viva Demo and check the USB or emulator connection."
                            : "Check your internet connection and try again.")
                        .setPositiveButton("Retry", (dialog, which) -> view.loadUrl(request.getUrl().toString()))
                        .setNegativeButton("Close", null)
                        .show();
                }
            }
        });
        webView.setWebChromeClient(new WebChromeClient() {
            @Override
            public boolean onShowFileChooser(WebView view, ValueCallback<Uri[]> callback, FileChooserParams params) {
                if (pendingFile != null) pendingFile.onReceiveValue(null);
                pendingFile = callback;
                try {
                    startActivityForResult(params.createIntent(), PICK_FILE);
                } catch (ActivityNotFoundException error) {
                    pendingFile = null;
                    callback.onReceiveValue(null);
                    Toast.makeText(MainActivity.this, "No file picker is available.", Toast.LENGTH_SHORT).show();
                }
                return true;
            }
        });
        webView.setDownloadListener((url, agent, disposition, mime, length) -> download(url, agent, disposition, mime));
    }

    private void showOrganizationPicker() {
        EditText input = new EditText(this);
        input.setSingleLine(true);
        input.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI);
        input.setHint("Organization URL slug");
        input.setText(getPreferences(MODE_PRIVATE).getString(ORGANIZATION, ""));
        LinearLayout content = new LinearLayout(this);
        content.setPadding(dp(20), 0, dp(20), 0);
        content.addView(input, new LinearLayout.LayoutParams(-1, -2));
        AlertDialog dialog = new AlertDialog.Builder(this)
            .setTitle("Switch organization")
            .setMessage("Enter the slug from your organization’s CGMS link. Leave it blank for the main workspace.")
            .setView(content)
            .setPositiveButton("Open", null)
            .setNegativeButton("Cancel", null)
            .create();
        dialog.setOnShowListener(visible -> dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(button -> {
            String slug = input.getText().toString().trim().toLowerCase(Locale.ROOT);
            try {
                openWorkspace(slug);
                getPreferences(MODE_PRIVATE).edit().putString(ORGANIZATION, slug).apply();
                dialog.dismiss();
            } catch (IllegalArgumentException error) {
                input.setError(error.getMessage());
            }
        }));
        dialog.show();
    }

    private void openWorkspace(String slug) {
        webView.loadUrl(endpoint.workspace(slug));
    }

    private void download(String url, String agent, String disposition, String mime) {
        if (!endpoint.owns(url)) {
            Toast.makeText(this, "Open CGMS in your browser to download this file.", Toast.LENGTH_LONG).show();
            return;
        }
        String filename = URLUtil.guessFileName(url, disposition, mime);
        DownloadManager.Request request = new DownloadManager.Request(Uri.parse(url))
            .setTitle(filename)
            .setNotificationVisibility(DownloadManager.Request.VISIBILITY_VISIBLE_NOTIFY_COMPLETED);
        if (Build.VERSION.SDK_INT >= 29) {
            request.setDestinationInExternalPublicDir(Environment.DIRECTORY_DOWNLOADS, filename);
        } else {
            request.setDestinationInExternalFilesDir(this, Environment.DIRECTORY_DOWNLOADS, filename);
        }
        if (mime != null) request.setMimeType(mime);
        if (agent != null) request.addRequestHeader("User-Agent", agent);
        String cookies = CookieManager.getInstance().getCookie(url);
        if (cookies != null) request.addRequestHeader("Cookie", cookies);
        getSystemService(DownloadManager.class).enqueue(request);
    }

    private void openInBrowser(Uri uri) {
        try {
            startActivity(new Intent(Intent.ACTION_VIEW, uri));
        } catch (ActivityNotFoundException error) {
            Toast.makeText(this, "No browser is available to open this link.", Toast.LENGTH_SHORT).show();
        }
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode == PICK_FILE && pendingFile != null) {
            Uri[] files = WebChromeClient.FileChooserParams.parseResult(resultCode, data);
            if (files != null) files = Arrays.stream(files).filter(uri -> "content".equals(uri.getScheme())).toArray(Uri[]::new);
            pendingFile.onReceiveValue(files);
            pendingFile = null;
        }
    }

    // Android 13 and later use the OnBackInvokedCallback registered in onCreate.
    @android.annotation.SuppressLint("GestureBackNavigation")
    @Override
    public void onBackPressed() {
        goBack();
    }

    private void goBack() {
        if (webView.canGoBack()) webView.goBack();
        else finish();
    }

    @Override
    protected void onDestroy() {
        if (pendingFile != null) pendingFile.onReceiveValue(null);
        if (webView != null) {
            ((ViewGroup) webView.getParent()).removeView(webView);
            webView.destroy();
        }
        super.onDestroy();
    }

    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }
}
