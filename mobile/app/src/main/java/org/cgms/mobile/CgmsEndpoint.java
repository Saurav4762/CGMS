package org.cgms.mobile;

import java.net.URI;
import java.util.regex.Pattern;

final class CgmsEndpoint {
    private static final Pattern ORGANIZATION = Pattern.compile("[a-z0-9]+(?:-[a-z0-9]+)*");
    private final URI origin;

    CgmsEndpoint(String url) {
        origin = URI.create(url);
    }

    String workspace(String slug) {
        if (!slug.isEmpty() && (slug.length() < 2 || slug.length() > 48 || !ORGANIZATION.matcher(slug).matches())) {
            throw new IllegalArgumentException("Enter the URL slug provided by your administrator.");
        }
        return origin.resolve(slug.isEmpty() ? "/" : "/org/" + slug + "/").toString();
    }

    boolean owns(String url) {
        try {
            URI candidate = URI.create(url);
            return origin.getScheme().equalsIgnoreCase(candidate.getScheme()) &&
                origin.getHost().equalsIgnoreCase(candidate.getHost()) &&
                candidate.getRawUserInfo() == null &&
                port(origin) == port(candidate);
        } catch (IllegalArgumentException error) {
            return false;
        }
    }

    private static int port(URI url) {
        return url.getPort() != -1 ? url.getPort() : ("https".equalsIgnoreCase(url.getScheme()) ? 443 : 80);
    }
}
